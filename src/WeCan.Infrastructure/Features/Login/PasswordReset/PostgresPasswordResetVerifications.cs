using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.VerifyPasswordResetOtp;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.PasswordReset;

/// <summary>
/// Checks reset codes and issues reset tokens on the password reset role, in one transaction per attempt.
/// </summary>
/// <remarks>
/// The code's row is locked before it is compared. A concurrent attempt waits, then finds the code ended or its
/// count raised, so a code can be used once and never guessed more than five times.
/// </remarks>
internal sealed class PostgresPasswordResetVerifications(
    [FromKeyedServices(DependencyInjection.PasswordResetDatabase)] NpgsqlDataSource dataSource)
    : IPasswordResetVerifications
{
    // A live recovery code of any account that is not deleted. Ended, expired and used-up codes are not
    // matched.
    private const string LiveCode = """
        SELECT c.code_verifier, c.user_id
        FROM wecan.verification_challenges c
        JOIN wecan.users u ON u.id = c.user_id
        WHERE c.id = @reset AND c.purpose = @purpose AND c.invalidated_at IS NULL AND c.expires_at > @now
          AND u.status IN (1, 2, 3, 4, 6)
        FOR UPDATE OF c
        """;

    public async Task<bool> VerifyAsync(ResetCodeAttempt attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        var now = RegistrationSql.Truncate(attempt.AttemptedAt);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        byte[] stored;
        Guid userId;
        await using (var read = new NpgsqlCommand(LiveCode, connection, transaction))
        {
            read.Add("reset", NpgsqlDbType.Uuid, attempt.ResetId);
            read.Add("purpose", NpgsqlDbType.Smallint, (short)VerificationPurpose.Recovery);
            read.Add("now", NpgsqlDbType.TimestampTz, now);
            await using var reader = await read.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return false;
            }

            stored = await reader.GetFieldValueAsync<byte[]>(0, cancellationToken);
            userId = await reader.GetFieldValueAsync<Guid>(1, cancellationToken);
        }

        if (!CryptographicOperations.FixedTimeEquals(attempt.CodeVerifier, stored))
        {
            // The guess that reaches the limit also ends the code.
            await using (var count = new NpgsqlCommand("""
                UPDATE wecan.verification_challenges
                SET failed_attempts = failed_attempts + 1,
                    invalidated_at = CASE WHEN failed_attempts + 1 >= @limit THEN @now END
                WHERE id = @reset
                """, connection, transaction))
            {
                count.Add("limit", NpgsqlDbType.Smallint, (short)OneTimeCode.MaxFailedAttempts);
                count.Add("now", NpgsqlDbType.TimestampTz, now);
                count.Add("reset", NpgsqlDbType.Uuid, attempt.ResetId);
                await count.ExecuteNonQueryAsync(cancellationToken);
            }

            await RegistrationSql.RecordEventAsync(connection, transaction, LoginEvents.PasswordResetCodeRejected,
                now, cancellationToken, userId);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        // A code works once. Only the newest token of the account stays live.
        await using (var issue = new NpgsqlCommand("""
            UPDATE wecan.verification_challenges SET invalidated_at = @now WHERE id = @reset;
            UPDATE wecan.password_reset_tokens SET revoked_at = greatest(@now, issued_at)
            WHERE user_id = @user AND revoked_at IS NULL;
            INSERT INTO wecan.password_reset_tokens (id, user_id, token_verifier, issued_at, expires_at)
            VALUES (@token, @user, @verifier, @now, @expires);
            """, connection, transaction))
        {
            issue.Add("now", NpgsqlDbType.TimestampTz, now);
            issue.Add("reset", NpgsqlDbType.Uuid, attempt.ResetId);
            issue.Add("user", NpgsqlDbType.Uuid, userId);
            issue.Add("token", NpgsqlDbType.Uuid, attempt.TokenId);
            issue.Add("verifier", NpgsqlDbType.Bytea, attempt.TokenVerifier);
            issue.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(attempt.TokenExpiresAt));
            await issue.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, LoginEvents.PasswordResetVerified, now,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<Guid?> UseTokenAsync(byte[] tokenVerifier, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokenVerifier);
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.password_reset_tokens SET revoked_at = greatest(@now, issued_at)
            WHERE token_verifier = @verifier AND revoked_at IS NULL AND expires_at > @now
            RETURNING user_id
            """);
        command.Add("verifier", NpgsqlDbType.Bytea, tokenVerifier);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await command.ExecuteScalarAsync(cancellationToken) is Guid userId ? userId : null;
    }
}
