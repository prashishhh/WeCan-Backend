using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure.Features.Staff.Sessions;

/// <summary>Staff sign-ins and sessions on the staff role.</summary>
/// <remarks>
/// <para>
/// An unknown address, an account without a password and a wrong password each cost one full hash, so the timing does
/// not reveal who is on the team.
/// </para>
/// <para>
/// An accepted code moves the account's step forward in the same transaction, under the account's row lock, so one code
/// cannot start two sessions or confirm twice.
/// </para>
/// </remarks>
internal sealed class PostgresStaffSessions(
    [FromKeyedServices(DependencyInjection.StaffDatabase)] NpgsqlDataSource dataSource,
    IPasswordHasher<Account> hasher, AuthenticatorSecretProtector protector) : IStaffSessions
{
    // Created once per process from a random value nobody knows, so no password can match it.
    private static readonly Lazy<string> Decoy = new(() => new PasswordHasher<Account>()
        .HashPassword(Account.ForPasswordCheck(Guid.Empty), Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));

    // Writing the time of use at most once a minute keeps the idle limit exact enough and the writes few.
    private static readonly TimeSpan UseInterval = TimeSpan.FromMinutes(1);

    public async Task<StartedStaffSession?> StartAsync(StaffSignInAttempt attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        var now = RegistrationSql.Truncate(attempt.At);
        Guid? staffId = null;
        string? hash = null;
        await using (var find = dataSource.CreateCommand(
            "SELECT id, password_hash FROM wecan.staff_accounts WHERE normalized_email = @email AND status = 2"))
        {
            find.Add("email", NpgsqlDbType.Text, attempt.EmailLookupKey);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                staffId = reader.GetGuid(0);
                hash = reader.GetString(1);
            }
        }

        // No connection is held while the hash is computed.
        var matches = hasher.VerifyHashedPassword(Account.ForPasswordCheck(staffId ?? Guid.Empty), hash ?? Decoy.Value,
            attempt.Password) != PasswordVerificationResult.Failed;
        if (staffId is not { } id || !matches)
        {
            return null;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // The account must still have the password that was just checked: a reset or a close may have come in between.
        if (!await UseCodeAsync(connection, transaction, id, hash, attempt.Code, now, cancellationToken))
        {
            return null;
        }

        var expiresAt = now + StaffRules.SessionLifetime;
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.staff_sessions
                (id, staff_id, token_verifier, created_at, last_used_at, confirmed_at, expires_at)
            VALUES (@id, @staff, @verifier, @now, @now, @now, @expires)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
            command.Add("staff", NpgsqlDbType.Uuid, id);
            command.Add("verifier", NpgsqlDbType.Bytea, attempt.TokenVerifier);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("expires", NpgsqlDbType.TimestampTz, expiresAt);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await StaffSql.RecordAsync(connection, transaction, StaffActionKind.SignedIn, id, subjectStaffId: null,
            reason: null, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new StartedStaffSession(id, expiresAt);
    }

    public async Task<StaffAccess?> FindAsync(byte[] tokenVerifier, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            WITH found AS (
                SELECT s.id, s.staff_id, a.role, s.confirmed_at
                FROM wecan.staff_sessions s JOIN wecan.staff_accounts a ON a.id = s.staff_id
                WHERE s.token_verifier = @verifier AND s.ended_at IS NULL AND s.expires_at > @now
                  AND s.last_used_at > @now - @idle AND a.status = 2
            ), used AS (
                UPDATE wecan.staff_sessions s SET last_used_at = @now FROM found
                WHERE s.id = found.id AND s.last_used_at <= @now - @interval
            )
            SELECT id, staff_id, role, confirmed_at FROM found
            """);
        command.Add("verifier", NpgsqlDbType.Bytea, tokenVerifier);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("idle", NpgsqlDbType.Interval, StaffRules.IdleLifetime);
        command.Add("interval", NpgsqlDbType.Interval, UseInterval);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new StaffAccess(reader.GetGuid(0), reader.GetGuid(1), (StaffRole)reader.GetInt16(2),
                await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken))
            : null;
    }

    public async Task<bool> ConfirmAsync(Guid sessionId, string code, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        Guid staffId;
        await using (var find = new NpgsqlCommand(
            "SELECT staff_id FROM wecan.staff_sessions WHERE id = @id AND ended_at IS NULL AND expires_at > @now",
            connection, transaction))
        {
            find.Add("id", NpgsqlDbType.Uuid, sessionId);
            find.Add("now", NpgsqlDbType.TimestampTz, now);
            if (await find.ExecuteScalarAsync(cancellationToken) is not Guid found)
            {
                return false;
            }

            staffId = found;
        }

        if (!await UseCodeAsync(connection, transaction, staffId, passwordHash: null, code, now, cancellationToken))
        {
            return false;
        }

        await using (var command = new NpgsqlCommand(
            "UPDATE wecan.staff_sessions SET confirmed_at = @now WHERE id = @id AND ended_at IS NULL",
            connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, sessionId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return false;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task EndAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.staff_sessions SET ended_at = greatest(@now, created_at) WHERE id = @id AND ended_at IS NULL
            """);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Locks the active account, checks the code and moves its step forward.
    private async Task<bool> UseCodeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid staffId,
        string? passwordHash, string code, DateTimeOffset now, CancellationToken cancellationToken)
    {
        byte[] stored;
        long? lastStep;
        await using (var account = new NpgsqlCommand("""
            SELECT authenticator_secret, authenticator_step FROM wecan.staff_accounts
            WHERE id = @staff AND status = 2 AND (@hash IS NULL OR password_hash = @hash)
            FOR UPDATE
            """, connection, transaction))
        {
            account.Add("staff", NpgsqlDbType.Uuid, staffId);
            account.Add("hash", NpgsqlDbType.Text, (object?)passwordHash ?? DBNull.Value);
            await using var reader = await account.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return false;
            }

            stored = await reader.GetFieldValueAsync<byte[]>(0, cancellationToken);
            lastStep = await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetInt64(1);
        }

        if (protector.Unprotect(staffId, stored) is not { } secret
            || AuthenticatorCode.Match(secret, code, now, lastStep) is not { } step)
        {
            return false;
        }

        await using var command = new NpgsqlCommand(
            "UPDATE wecan.staff_accounts SET authenticator_step = @step WHERE id = @staff", connection, transaction);
        command.Add("step", NpgsqlDbType.Bigint, step);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }
}
