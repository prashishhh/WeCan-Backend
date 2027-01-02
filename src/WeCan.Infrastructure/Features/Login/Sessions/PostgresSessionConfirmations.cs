using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Domain.Features.Login;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.Sessions;

/// <summary>Stores the confirmations of who is using a session on the sessions role.</summary>
/// <remarks>
/// Every step requires a live session of an active account whose security stamp is unchanged since the start.
/// Starting and completing take the account's admission lock, which a password reset and every sign-out of all devices
/// take too, so a confirmation never slips past one of them.
/// </remarks>
internal sealed class PostgresSessionConfirmations(
    [FromKeyedServices(DependencyInjection.SessionsDatabase)] NpgsqlDataSource dataSource) : ISessionConfirmations
{
    public async Task<bool> StartAsync(NewSessionConfirmation confirmation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        var now = RegistrationSql.Truncate(confirmation.Now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockAsync(connection, transaction, confirmation.UserId, cancellationToken);
        await using (var replace = new NpgsqlCommand("""
            UPDATE wecan.session_confirmations SET used_at = @now WHERE session_id = @session AND used_at IS NULL
            """, connection, transaction))
        {
            replace.Add("session", NpgsqlDbType.Uuid, confirmation.SessionId);
            replace.Add("now", NpgsqlDbType.TimestampTz, now);
            await replace.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var insert = new NpgsqlCommand("""
            INSERT INTO wecan.session_confirmations
                (id, session_id, confirmation_verifier, credential_stamp, created_at, expires_at)
            SELECT @id, s.id, @verifier, u.security_stamp, @now, @expires
            FROM wecan.user_sessions s JOIN wecan.users u ON u.id = s.user_id
            WHERE s.id = @session AND s.user_id = @user AND s.revoked_at IS NULL AND s.expires_at > @now
              AND u.status = 1
            """, connection, transaction))
        {
            insert.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
            insert.Add("session", NpgsqlDbType.Uuid, confirmation.SessionId);
            insert.Add("user", NpgsqlDbType.Uuid, confirmation.UserId);
            insert.Add("verifier", NpgsqlDbType.Bytea, confirmation.ConfirmationVerifier);
            insert.Add("now", NpgsqlDbType.TimestampTz, now);
            insert.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(confirmation.ExpiresAt));
            if (await insert.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return false;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<Guid?> FindOpenAsync(byte[] confirmationVerifier, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmationVerifier);
        await using var command = dataSource.CreateCommand("""
            SELECT s.user_id
            FROM wecan.session_confirmations c
            JOIN wecan.user_sessions s ON s.id = c.session_id
            JOIN wecan.users u ON u.id = s.user_id
            WHERE c.confirmation_verifier = @verifier AND c.approved_at IS NULL AND c.used_at IS NULL
              AND c.expires_at > @now AND s.revoked_at IS NULL AND s.expires_at > @now AND u.status = 1
              AND u.security_stamp IS NOT DISTINCT FROM c.credential_stamp
            """);
        command.Add("verifier", NpgsqlDbType.Bytea, confirmationVerifier);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    public async Task<bool> ApproveAsync(SessionApproval approval, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(approval);
        // One statement: of two concurrent approvals, the second finds approved_at already set.
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.session_confirmations AS c
            SET approved_at = @now, code_verifier = @code, code_challenge = @challenge, code_expires_at = @expires
            FROM wecan.user_sessions s JOIN wecan.users u ON u.id = s.user_id
            WHERE c.confirmation_verifier = @verifier AND c.approved_at IS NULL AND c.used_at IS NULL
              AND c.expires_at > @now AND s.id = c.session_id AND s.user_id = @user AND s.revoked_at IS NULL
              AND s.expires_at > @now AND u.status = 1
              AND u.security_stamp IS NOT DISTINCT FROM c.credential_stamp
            """);
        command.Add("verifier", NpgsqlDbType.Bytea, approval.ConfirmationVerifier);
        command.Add("user", NpgsqlDbType.Uuid, approval.UserId);
        command.Add("code", NpgsqlDbType.Bytea, approval.CodeVerifier);
        command.Add("challenge", NpgsqlDbType.Text, approval.CodeChallenge);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(approval.Now));
        command.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(approval.CodeExpiresAt));
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<SessionConfirmationOutcome> CompleteAsync(SessionConfirmationAttempt attempt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        var now = RegistrationSql.Truncate(attempt.Now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockAsync(connection, transaction, attempt.UserId, cancellationToken);
        if (!await IsActiveAsync(connection, transaction, attempt.UserId, cancellationToken))
        {
            return SessionConfirmationOutcome.Unavailable;
        }

        // The code ends whatever follows, so one that leaked cannot be tried again with another session or verifier.
        Guid sessionId;
        string challenge;
        string? stamp;
        await using (var use = new NpgsqlCommand("""
            UPDATE wecan.session_confirmations SET used_at = @now
            WHERE code_verifier = @code AND used_at IS NULL AND code_expires_at > @now
            RETURNING session_id, code_challenge, credential_stamp
            """, connection, transaction))
        {
            use.Add("code", NpgsqlDbType.Bytea, attempt.CodeVerifier);
            use.Add("now", NpgsqlDbType.TimestampTz, now);
            await using var reader = await use.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return SessionConfirmationOutcome.Rejected;
            }

            sessionId = reader.GetGuid(0);
            challenge = reader.GetString(1);
            stamp = await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2);
        }

        var confirmed = sessionId == attempt.SessionId
            && ExternalSignInRules.VerifierMatches(attempt.PkceVerifier, challenge)
            && await ConfirmAsync(connection, transaction, attempt, stamp, now, cancellationToken);
        if (confirmed)
        {
            await RegistrationSql.RecordEventAsync(connection, transaction, LoginEvents.SessionConfirmed, now,
                cancellationToken, attempt.UserId);
        }

        await transaction.CommitAsync(cancellationToken);
        return confirmed ? SessionConfirmationOutcome.Confirmed : SessionConfirmationOutcome.Rejected;
    }

    private static async Task<bool> ConfirmAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        SessionConfirmationAttempt attempt, string? stamp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.user_sessions AS s SET confirmed_at = @now
            FROM wecan.users u
            WHERE s.id = @session AND s.user_id = @user AND s.revoked_at IS NULL AND s.expires_at > @now
              AND u.id = s.user_id AND u.security_stamp IS NOT DISTINCT FROM @stamp
            """, connection, transaction);
        command.Add("session", NpgsqlDbType.Uuid, attempt.SessionId);
        command.Add("user", NpgsqlDbType.Uuid, attempt.UserId);
        command.Add("stamp", NpgsqlDbType.Text, (object?)stamp ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static async Task<bool> IsActiveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT status = 1 FROM wecan.users WHERE id = @user", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    private static async Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@name, 0))",
            connection, transaction);
        command.Add("name", NpgsqlDbType.Text, PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
