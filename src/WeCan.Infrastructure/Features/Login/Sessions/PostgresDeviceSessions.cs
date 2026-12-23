using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Abstractions;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Domain.Features.Login;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Infrastructure.Features.Login.Sessions;

/// <summary>
/// Device sessions in <c>wecan.user_sessions</c>, written through the sessions role, each linked to an OpenIddict
/// authorization that holds the device's tokens.
/// </summary>
/// <remarks>
/// <para>
/// The authorization is created first, then the session is admitted in one transaction under a lock per account:
/// the account must be active, a chosen session is signed out, and the live sessions are counted. A refused admission
/// revokes the unused authorization. A session counts as live only while its authorization is still valid, so a
/// sign-in that the token server ended, for example after refresh-token reuse, frees its slot.
/// </para>
/// <para>
/// The token server's own tables are changed only through OpenIddict's managers on the serving role. A signed-out
/// session's authorization and tokens are revoked after the session row commits; if that step fails, the session
/// still cannot refresh, because every refresh checks the row.
/// </para>
/// </remarks>
internal sealed class PostgresDeviceSessions(
    [FromKeyedServices(DependencyInjection.SessionsDatabase)] NpgsqlDataSource dataSource,
    IOpenIddictApplicationManager applications,
    IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens) : IDeviceSessions
{
    // Taken by every admission and by a password reset, so a sign-in never slips past a reset of the same account.
    internal const string AdmissionLockPrefix = "wecan:session-admission:";

    public async Task<SessionAdmission> AdmitAsync(NewSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var authorization = await CreateAuthorizationAsync(session, cancellationToken);
        var authorizationId = await authorizations.GetIdAsync(authorization, cancellationToken)
            ?? throw new InvalidOperationException("The token server returned an authorization without an id.");

        var (admission, replacedAuthorization) = await AdmitRowAsync(session, Guid.Parse(authorizationId),
            cancellationToken);
        if (admission is not SessionAdmission.Admitted)
        {
            await authorizations.TryRevokeAsync(authorization, cancellationToken);
        }

        if (replacedAuthorization is { } replaced)
        {
            await RevokeAuthorizationAsync(replaced, cancellationToken);
        }

        return admission;
    }

    public async Task CreateSelectionAsync(Guid userId, string token, DateTimeOffset now, DateTimeOffset expiresAt,
        string? credentialStamp, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.session_selections (id, user_id, token_hash, created_at, expires_at, credential_stamp)
            VALUES (@id, @user, @hash, @now, @expires, @stamp)
            """);
        command.Parameters.Add(new NpgsqlParameter("stamp", NpgsqlDbType.Text)
        {
            Value = (object?)credentialStamp ?? DBNull.Value
        });
        Add(command, "id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        Add(command, "user", NpgsqlDbType.Uuid, userId);
        Add(command, "hash", NpgsqlDbType.Bytea, Hash(token));
        Add(command, "now", NpgsqlDbType.TimestampTz, now.UtcDateTime);
        Add(command, "expires", NpgsqlDbType.TimestampTz, expiresAt.UtcDateTime);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ConsumedSelection?> ConsumeSelectionAsync(string token, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // One statement: of two concurrent uses, the second finds used_at already set.
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.session_selections SET used_at = @now
            WHERE token_hash = @hash AND used_at IS NULL AND expires_at > @now
            RETURNING user_id, credential_stamp
            """);
        Add(command, "hash", NpgsqlDbType.Bytea, Hash(token));
        Add(command, "now", NpgsqlDbType.TimestampTz, now.UtcDateTime);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new ConsumedSelection(await reader.GetFieldValueAsync<Guid>(0, cancellationToken),
            await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1));
    }

    public async Task<DateTimeOffset?> RenewAsync(Guid sessionId, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.user_sessions AS s SET last_seen_at = @now
            FROM wecan.users AS u
            WHERE s.id = @session AND s.user_id = @user AND u.id = s.user_id AND u.status = 1
              AND s.revoked_at IS NULL AND s.expires_at > @now AND s.last_seen_at > @now - @idle
              AND s.last_seen_at <= @now
            RETURNING s.expires_at
            """);
        Add(command, "session", NpgsqlDbType.Uuid, sessionId);
        Add(command, "user", NpgsqlDbType.Uuid, userId);
        Add(command, "now", NpgsqlDbType.TimestampTz, now.UtcDateTime);
        Add(command, "idle", NpgsqlDbType.Interval, DeviceSessions.IdleLifetime);
        return await command.ExecuteScalarAsync(cancellationToken) is DateTime expiresAt
            ? new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc))
            : null;
    }

    public async Task<bool> IsLiveAsync(Guid sessionId, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // One indexed lookup per request. The authorization join catches a sign-in ended by refresh token reuse.
        await using var command = dataSource.CreateCommand("""
            SELECT EXISTS (
                SELECT 1 FROM wecan.user_sessions AS s
                JOIN wecan.openiddict_authorizations AS a ON a.id = s.authorization_id
                WHERE s.id = @session AND s.user_id = @user AND s.revoked_at IS NULL
                  AND s.expires_at > @now AND s.last_seen_at > @now - @idle AND a.status = 'valid')
            """);
        Add(command, "session", NpgsqlDbType.Uuid, sessionId);
        Add(command, "user", NpgsqlDbType.Uuid, userId);
        Add(command, "now", NpgsqlDbType.TimestampTz, now.UtcDateTime);
        Add(command, "idle", NpgsqlDbType.Interval, DeviceSessions.IdleLifetime);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task<IReadOnlyList<ActiveSession>?> ListAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        if (!await IsActiveAsync(connection, null, userId, cancellationToken))
        {
            return null;
        }

        var live = await LiveAsync(connection, null, userId, now, cancellationToken);
        live.Reverse();
        return live;
    }

    public async Task<int?> SignOutAsync(Guid userId, SignOutScope scope, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var ended = new List<Guid>();
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            if (!await IsActiveAsync(connection, transaction, userId, cancellationToken))
            {
                return null;
            }

            // Only live sessions of this account: an ended one, or one of another account, is simply not matched.
            // The row lock taken by UPDATE lets only one of two concurrent sign-outs of a session succeed.
            await using (var command = new NpgsqlCommand("""
                UPDATE wecan.user_sessions AS s SET revoked_at = @now
                FROM wecan.openiddict_authorizations AS a
                WHERE a.id = s.authorization_id AND s.user_id = @user AND s.revoked_at IS NULL
                  AND s.expires_at > @now AND s.last_seen_at > @now - @idle AND a.status = 'valid'
                  AND (CASE WHEN @keep THEN s.id <> @session ELSE s.id = @session END)
                RETURNING s.authorization_id
                """, connection, transaction))
            {
                var (sessionId, keep) = scope switch
                {
                    SignOutScope.One one => (one.SessionId, false),
                    SignOutScope.AllExcept others => (others.KeptSessionId, true),
                    _ => throw new InvalidOperationException("Unexpected sign-out scope.")
                };
                Add(command, "user", NpgsqlDbType.Uuid, userId);
                Add(command, "session", NpgsqlDbType.Uuid, sessionId);
                Add(command, "keep", NpgsqlDbType.Boolean, keep);
                Add(command, "now", NpgsqlDbType.TimestampTz, now.UtcDateTime);
                Add(command, "idle", NpgsqlDbType.Interval, DeviceSessions.IdleLifetime);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    ended.Add(reader.GetGuid(0));
                }
            }

            foreach (var _ in ended)
            {
                await RecordAsync(connection, transaction, LoginEvents.SessionSignedOut, userId, now,
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        // The rows are committed, so the sessions already fail every request; revoking the tokens completes it.
        foreach (var authorizationId in ended)
        {
            await RevokeAuthorizationAsync(authorizationId, CancellationToken.None);
        }

        return ended.Count;
    }

    private static async Task<bool> IsActiveAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT status FROM wecan.users WHERE id = @user", connection,
            transaction);
        Add(command, "user", NpgsqlDbType.Uuid, userId);
        return await command.ExecuteScalarAsync(cancellationToken) is short status && status == 1;
    }

    private static async Task<bool> HasStampAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, string stamp, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT security_stamp IS NOT DISTINCT FROM @stamp FROM wecan.users WHERE id = @user", connection,
            transaction);
        Add(command, "user", NpgsqlDbType.Uuid, userId);
        Add(command, "stamp", NpgsqlDbType.Text, stamp);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    private async Task<object> CreateAuthorizationAsync(NewSession session, CancellationToken cancellationToken)
    {
        var application = await applications.FindByClientIdAsync(session.ClientId, cancellationToken)
            ?? throw new InvalidOperationException("The app client is not registered.");
        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = await applications.GetIdAsync(application, cancellationToken),
            CreationDate = session.Now,
            Status = Statuses.Valid,
            Subject = session.UserId.ToString("D"),
            // Ad hoc: belongs to this one sign-in, and is pruned once its tokens are gone.
            Type = AuthorizationTypes.AdHoc
        };
        descriptor.Scopes.UnionWith(session.Scopes);
        return await authorizations.CreateAsync(descriptor, cancellationToken);
    }

    private async Task<(SessionAdmission Admission, Guid? ReplacedAuthorization)> AdmitRowAsync(NewSession session,
        Guid authorizationId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@name, 0))",
                         connection, transaction))
        {
            Add(command, "name", NpgsqlDbType.Text, AdmissionLockPrefix + session.UserId.ToString("D"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!await IsActiveAsync(connection, transaction, session.UserId, cancellationToken))
        {
            return (new SessionAdmission.AccountUnavailable(), null);
        }

        // A password reset takes the same lock, so this sees either the old stamp before the reset or the new one.
        if (session.CredentialStamp is { } stamp
            && !await HasStampAsync(connection, transaction, session.UserId, stamp, cancellationToken))
        {
            return (new SessionAdmission.CredentialsChanged(), null);
        }

        Guid? replacedAuthorization = null;
        if (session.Replacing is { } replacing)
        {
            await using var command = new NpgsqlCommand("""
                UPDATE wecan.user_sessions SET revoked_at = @now
                WHERE id = @session AND user_id = @user AND revoked_at IS NULL
                RETURNING authorization_id
                """, connection, transaction);
            Add(command, "session", NpgsqlDbType.Uuid, replacing);
            Add(command, "user", NpgsqlDbType.Uuid, session.UserId);
            Add(command, "now", NpgsqlDbType.TimestampTz, session.Now.UtcDateTime);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                replacedAuthorization = await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetGuid(0);
                await reader.CloseAsync();
                await RecordAsync(connection, transaction, LoginEvents.SessionReplaced, session.UserId, session.Now,
                    cancellationToken);
            }
        }

        var live = await LiveAsync(connection, transaction, session.UserId, session.Now, cancellationToken);
        if (live.Count >= DeviceSessions.MaxActive)
        {
            // Nothing is kept, including a sign-out chosen when another device took the free slot meanwhile.
            await transaction.RollbackAsync(cancellationToken);
            return (new SessionAdmission.LimitReached(live), null);
        }

        var sessionId = Guid.CreateVersion7();
        var expiresAt = session.Now + DeviceSessions.AbsoluteLifetime;
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.user_sessions
                (id, user_id, authorization_id, device_label, created_at, last_seen_at, expires_at)
            VALUES (@id, @user, @authorization, @label, @now, @now, @expires)
            """, connection, transaction))
        {
            Add(command, "id", NpgsqlDbType.Uuid, sessionId);
            Add(command, "user", NpgsqlDbType.Uuid, session.UserId);
            Add(command, "authorization", NpgsqlDbType.Uuid, authorizationId);
            Add(command, "label", NpgsqlDbType.Varchar, session.DeviceLabel);
            Add(command, "now", NpgsqlDbType.TimestampTz, session.Now.UtcDateTime);
            Add(command, "expires", NpgsqlDbType.TimestampTz, expiresAt.UtcDateTime);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RecordAsync(connection, transaction, LoginEvents.SessionStarted, session.UserId, session.Now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (new SessionAdmission.Admitted(sessionId, authorizationId.ToString("D"), expiresAt),
            replacedAuthorization);
    }

    private static async Task<List<ActiveSession>> LiveAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT s.id, s.device_label, s.created_at, s.last_seen_at
            FROM wecan.user_sessions AS s
            JOIN wecan.openiddict_authorizations AS a ON a.id = s.authorization_id
            WHERE s.user_id = @user AND s.revoked_at IS NULL AND s.expires_at > @now
              AND s.last_seen_at > @now - @idle AND a.status = 'valid'
            ORDER BY s.last_seen_at, s.id
            """, connection, transaction);
        Add(command, "user", NpgsqlDbType.Uuid, userId);
        Add(command, "now", NpgsqlDbType.TimestampTz, now.UtcDateTime);
        Add(command, "idle", NpgsqlDbType.Interval, DeviceSessions.IdleLifetime);
        var live = new List<ActiveSession>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            live.Add(new ActiveSession(reader.GetGuid(0),
                await reader.IsDBNullAsync(1, cancellationToken) ? "Other device" : reader.GetString(1),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken)));
        }

        return live;
    }

    private async Task RevokeAuthorizationAsync(Guid authorizationId, CancellationToken cancellationToken)
    {
        var id = authorizationId.ToString("D");
        if (await authorizations.FindByIdAsync(id, cancellationToken) is { } authorization)
        {
            await authorizations.TryRevokeAsync(authorization, cancellationToken);
        }

        await tokens.RevokeByAuthorizationIdAsync(id, cancellationToken);
    }

    private static async Task RecordAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string eventType, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.user_security_events (id, user_id, event_type, created_at)
            VALUES (@id, @user, @type, @now)
            """, connection, transaction);
        Add(command, "id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        Add(command, "user", NpgsqlDbType.Uuid, userId);
        Add(command, "type", NpgsqlDbType.Text, eventType);
        Add(command, "now", NpgsqlDbType.TimestampTz, now.UtcDateTime);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Selection tokens carry 256 random bits, so a plain hash is enough to keep the bearer value out of the database.
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static void Add(NpgsqlCommand command, string name, NpgsqlDbType type, object value) =>
        command.Parameters.Add(new NpgsqlParameter(name, type) { Value = value });
}
