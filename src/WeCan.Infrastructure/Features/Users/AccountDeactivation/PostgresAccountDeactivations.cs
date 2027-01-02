using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Abstractions;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Login.Sessions;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Users.AccountDeletion;

namespace WeCan.Infrastructure.Features.Users.AccountDeactivation;

/// <summary>Account deactivations on the account deletion role, which handles every change of an account's state.</summary>
/// <remarks>
/// Deactivation and reactivation take the account's device admission lock, the lock every sign-in holds while it
/// starts a session, before they lock the account row. A sign-in either finishes before the deactivation, and its
/// session is signed out here, or starts after it and finds the account no longer active. Sessions end in the database
/// before the commit, so their tokens fail every request from then on; the token server's authorizations are revoked
/// after it.
/// </remarks>
internal sealed class PostgresAccountDeactivations(
    [FromKeyedServices(DependencyInjection.AccountDeletionDatabase)] NpgsqlDataSource dataSource,
    IOpenIddictAuthorizationManager authorizations) : IAccountDeactivations
{
    public async Task<DeactivationOutcome> DeactivateAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var at = RegistrationSql.Truncate(now);
        var ended = new List<Guid>();
        string? email;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await PostgresAccountDeletions.LockAsync(connection, transaction,
                PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"), cancellationToken);
            await using (var account = new NpgsqlCommand("""
                SELECT status, CASE WHEN email_confirmed THEN email END FROM wecan.users WHERE id = @user FOR UPDATE
                """, connection, transaction))
            {
                account.Add("user", NpgsqlDbType.Uuid, userId);
                await using var reader = await account.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken) || (AccountStatus)reader.GetInt16(0) != AccountStatus.Active)
                {
                    return new DeactivationOutcome.Unavailable();
                }

                email = await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1);
            }

            await using (var session = new NpgsqlCommand("""
                SELECT greatest(created_at, confirmed_at) >= @since FROM wecan.user_sessions
                WHERE id = @session AND user_id = @user AND revoked_at IS NULL AND expires_at > @now
                """, connection, transaction))
            {
                session.Add("session", NpgsqlDbType.Uuid, sessionId);
                session.Add("user", NpgsqlDbType.Uuid, userId);
                session.Add("since", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(signedInSince));
                session.Add("now", NpgsqlDbType.TimestampTz, at);
                switch (await session.ExecuteScalarAsync(cancellationToken))
                {
                    case true:
                        break;
                    case false:
                        return new DeactivationOutcome.SignInTooOld();
                    default:
                        return new DeactivationOutcome.Unavailable();
                }
            }

            await using (var command = new NpgsqlCommand("""
                UPDATE wecan.users SET status = 3, deactivated_at = @now WHERE id = @user;
                UPDATE wecan.discovery_profiles SET visible_since = NULL, consent_document_id = NULL
                WHERE user_id = @user AND visible_since IS NOT NULL;
                UPDATE wecan.password_reset_tokens SET revoked_at = greatest(@now, issued_at)
                WHERE user_id = @user AND revoked_at IS NULL;
                UPDATE wecan.user_sessions SET revoked_at = @now
                WHERE user_id = @user AND revoked_at IS NULL
                RETURNING authorization_id;
                """, connection, transaction))
            {
                command.Add("user", NpgsqlDbType.Uuid, userId);
                command.Add("now", NpgsqlDbType.TimestampTz, at);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                do
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        if (!await reader.IsDBNullAsync(0, cancellationToken))
                        {
                            ended.Add(reader.GetGuid(0));
                        }
                    }
                }
                while (await reader.NextResultAsync(cancellationToken));
            }

            await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.Deactivated, at,
                cancellationToken, userId);
            await transaction.CommitAsync(cancellationToken);
        }

        // The sessions already fail every request; revoking their token server entries completes the sign-out.
        foreach (var authorizationId in ended)
        {
            if (await authorizations.FindByIdAsync(authorizationId.ToString("D"), CancellationToken.None)
                is { } authorization)
            {
                await authorizations.TryRevokeAsync(authorization, CancellationToken.None);
            }
        }

        return new DeactivationOutcome.Deactivated(email, ended.Count);
    }

    public async Task<bool> IsDeactivatedAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT EXISTS (SELECT FROM wecan.users WHERE id = @user AND status = 3)");
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task CreateReactivationChoiceAsync(Guid userId, string token, string? credentialStamp,
        DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.reactivation_choices (id, user_id, token_hash, credential_stamp, created_at, expires_at)
            VALUES (@id, @user, @hash, @stamp, @now, @expires)
            """);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("hash", NpgsqlDbType.Bytea, Hash(token));
        command.Parameters.Add(new NpgsqlParameter("stamp", NpgsqlDbType.Text)
        {
            Value = (object?)credentialStamp ?? DBNull.Value
        });
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(expiresAt));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ReactivationOutcome> ReactivateAsync(string token, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        var at = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        // The choice is used up on its own, before anything else, so it works once whatever follows.
        Guid userId;
        string? stamp;
        await using (var consume = new NpgsqlCommand("""
            UPDATE wecan.reactivation_choices SET used_at = @now
            WHERE token_hash = @hash AND used_at IS NULL AND expires_at > @now
            RETURNING user_id, credential_stamp
            """, connection))
        {
            consume.Add("hash", NpgsqlDbType.Bytea, Hash(token));
            consume.Add("now", NpgsqlDbType.TimestampTz, at);
            await using var reader = await consume.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new ReactivationOutcome.Expired();
            }

            userId = reader.GetGuid(0);
            stamp = await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1);
        }

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await PostgresAccountDeletions.LockAsync(connection, transaction,
            PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"), cancellationToken);
        string? email;
        await using (var account = new NpgsqlCommand("""
            SELECT status, CASE WHEN email_confirmed THEN email END, security_stamp
            FROM wecan.users WHERE id = @user FOR UPDATE
            """, connection, transaction))
        {
            account.Add("user", NpgsqlDbType.Uuid, userId);
            await using var reader = await account.ExecuteReaderAsync(cancellationToken);
            // A password reset since the sign-in changed the stamp: the password that made the choice is no longer
            // valid.
            if (!await reader.ReadAsync(cancellationToken)
                || (AccountStatus)reader.GetInt16(0) != AccountStatus.Deactivated
                || (stamp is not null && (await reader.IsDBNullAsync(2, cancellationToken)
                    || !string.Equals(reader.GetString(2), stamp, StringComparison.Ordinal))))
            {
                return new ReactivationOutcome.Expired();
            }

            email = await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1);
        }

        await using (var command = new NpgsqlCommand(
                         "UPDATE wecan.users SET status = 1, deactivated_at = NULL WHERE id = @user RETURNING status",
                         connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            // A suspension or ban made while the account was deactivated applies now, so no notice calls it active.
            if ((AccountStatus)(short)(await command.ExecuteScalarAsync(cancellationToken))! != AccountStatus.Active)
            {
                email = null;
            }
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.Reactivated, at,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return new ReactivationOutcome.Reactivated(userId, email, stamp);
    }

    // Only a hash of the random choice token is stored; the token itself has 256 bits, so no key is needed.
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
