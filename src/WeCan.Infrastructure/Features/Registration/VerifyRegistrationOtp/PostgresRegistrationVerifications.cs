using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.VerifyRegistrationOtp;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.VerifyRegistrationOtp;

/// <summary>
/// Checks codes and issues registration tokens in one transaction, serialized per destination.
/// </summary>
/// <remarks>
/// Pending registrations do not reserve an address, so several drafts may exist for one destination. Holding the
/// destination lock while deciding guarantees that at most one live draft per destination is verified.
/// </remarks>
internal sealed class PostgresRegistrationVerifications(
    [FromKeyedServices(DependencyInjection.RegistrationDatabase)] NpgsqlDataSource dataSource,
    IVerificationHasher hasher) : IRegistrationVerifications
{
    // The newest live code of a live, unverified draft. Resend invalidates older codes, so there is at most one.
    private const string LiveChallenge = """
        SELECT c.id, c.destination_key, c.code_verifier, p.method, p.destination, p.expires_at
        FROM wecan.pending_registrations p
        JOIN wecan.verification_challenges c ON c.pending_registration_id = p.id AND c.purpose = @purpose
        WHERE p.id = @id AND p.verified_at IS NULL AND p.expires_at > @now
          AND c.invalidated_at IS NULL AND c.expires_at > @now
        ORDER BY c.created_at DESC
        LIMIT 1
        """;

    public async Task<VerificationOutcome> VerifyAsync(OtpAttempt attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        var now = RegistrationSql.Truncate(attempt.AttemptedAt);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await ReadChallengeAsync(connection, transaction, attempt.RegistrationId, now, cancellationToken)
            is not { } unlocked)
        {
            return new VerificationOutcome.Rejected();
        }

        // Re-read under the lock: a concurrent attempt, resend or verify may have changed the challenge.
        await RegistrationSql.LockDestinationAsync(connection, transaction, unlocked.DestinationKey, cancellationToken);
        if (await ReadChallengeAsync(connection, transaction, attempt.RegistrationId, now, cancellationToken)
            is not { } challenge)
        {
            return new VerificationOutcome.Rejected();
        }

        if (!CryptographicOperations.FixedTimeEquals(hasher.CodeVerifier(challenge.Id, attempt.Code),
                challenge.CodeVerifier))
        {
            await CountFailureAsync(connection, transaction, challenge.Id, now, cancellationToken);
            await RegistrationSql.RecordEventAsync(connection, transaction, RegistrationEvents.CodeRejected, now,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new VerificationOutcome.Rejected();
        }

        // A code works once, whatever happens next.
        await using (var consume = new NpgsqlCommand(
            "UPDATE wecan.verification_challenges SET invalidated_at = @now WHERE id = @challenge",
            connection, transaction))
        {
            consume.Add("now", NpgsqlDbType.TimestampTz, now);
            consume.Add("challenge", NpgsqlDbType.Uuid, challenge.Id);
            await consume.ExecuteNonQueryAsync(cancellationToken);
        }

        if (await AccountExistsAsync(connection, transaction, challenge.Method, challenge.Destination,
                cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return new VerificationOutcome.AccountExists();
        }

        var earlier = await FindVerifiedDraftAsync(connection, transaction, challenge.DestinationKey, now,
            cancellationToken);
        var (draftId, draftExpiresAt) = earlier ?? (attempt.RegistrationId, challenge.DraftExpiresAt);
        if (earlier is null)
        {
            await using var verify = new NpgsqlCommand(
                "UPDATE wecan.pending_registrations SET verified_at = @now WHERE id = @id", connection, transaction);
            verify.Add("now", NpgsqlDbType.TimestampTz, now);
            verify.Add("id", NpgsqlDbType.Uuid, draftId);
            await verify.ExecuteNonQueryAsync(cancellationToken);
        }

        var tokenExpiresAt = RegistrationToken.ExpiresAt(now, draftExpiresAt);
        await using (var issue = new NpgsqlCommand("""
            UPDATE wecan.registration_tokens SET revoked_at = greatest(@now, issued_at)
            WHERE pending_registration_id = @draft AND revoked_at IS NULL;
            INSERT INTO wecan.registration_tokens (id, pending_registration_id, token_verifier, issued_at, expires_at)
            VALUES (@token, @draft, @verifier, @now, @expires);
            """, connection, transaction))
        {
            issue.Add("now", NpgsqlDbType.TimestampTz, now);
            issue.Add("draft", NpgsqlDbType.Uuid, draftId);
            issue.Add("token", NpgsqlDbType.Uuid, attempt.TokenId);
            issue.Add("verifier", NpgsqlDbType.Bytea, attempt.TokenVerifier);
            issue.Add("expires", NpgsqlDbType.TimestampTz, tokenExpiresAt);
            await issue.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, RegistrationEvents.Verified, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new VerificationOutcome.Verified(earlier is not null, tokenExpiresAt, draftExpiresAt);
    }

    private sealed record Challenge(Guid Id, byte[] DestinationKey, byte[] CodeVerifier, RegistrationMethod Method,
        string Destination, DateTimeOffset DraftExpiresAt);

    private static async Task<Challenge?> ReadChallengeAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid registrationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(LiveChallenge, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, registrationId);
        command.Add("purpose", NpgsqlDbType.Smallint, (short)VerificationPurpose.Registration);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new Challenge(
            await reader.GetFieldValueAsync<Guid>(0, cancellationToken),
            await reader.GetFieldValueAsync<byte[]>(1, cancellationToken),
            await reader.GetFieldValueAsync<byte[]>(2, cancellationToken),
            (RegistrationMethod)await reader.GetFieldValueAsync<short>(3, cancellationToken),
            await reader.GetFieldValueAsync<string>(4, cancellationToken),
            await reader.GetFieldValueAsync<DateTimeOffset>(5, cancellationToken));
    }

    // Counts a wrong guess. The guess that reaches the limit also ends the code.
    private static async Task CountFailureAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid challengeId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.verification_challenges
            SET failed_attempts = failed_attempts + 1,
                invalidated_at = CASE WHEN failed_attempts + 1 >= @limit THEN @now END
            WHERE id = @challenge
            """, connection, transaction);
        command.Add("limit", NpgsqlDbType.Smallint, (short)OneTimeCode.MaxFailedAttempts);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("challenge", NpgsqlDbType.Uuid, challengeId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Matches the stored form of each method: Identity keeps normalized emails in upper case, the same form as the
    // email lookup key, and phone numbers in the same E.164 form as the draft.
    private static async Task<bool> AccountExistsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        RegistrationMethod method, string destination, CancellationToken cancellationToken)
    {
        var (sql, value) = method switch
        {
            RegistrationMethod.Email => ("SELECT EXISTS (SELECT FROM wecan.users WHERE normalized_email = @value)",
                (EmailDestination.TryCreate(destination)
                    ?? throw new InvalidOperationException("A stored draft holds an unusable address.")).LookupKey),
            RegistrationMethod.Phone => ("SELECT EXISTS (SELECT FROM wecan.users WHERE phone_number = @value)",
                destination),
            _ => throw new InvalidOperationException("Only email and phone drafts receive codes.")
        };
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Add("value", NpgsqlDbType.Text, value);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<(Guid Id, DateTimeOffset ExpiresAt)?> FindVerifiedDraftAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, byte[] destinationKey, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Lock the draft before replacing its credential. If an ineligible attempt closes it while
        // verification waits, PostgreSQL skips the deleted row and verification starts a fresh draft.
        await using var command = new NpgsqlCommand("""
            SELECT p.id, p.expires_at FROM wecan.pending_registrations p
            WHERE p.verified_at IS NOT NULL AND p.expires_at > @now
              AND EXISTS (SELECT FROM wecan.verification_challenges c
                          WHERE c.pending_registration_id = p.id AND c.destination_key = @key)
            ORDER BY p.verified_at DESC
            LIMIT 1 FOR UPDATE OF p
            """, connection, transaction);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("key", NpgsqlDbType.Bytea, destinationKey);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return (await reader.GetFieldValueAsync<Guid>(0, cancellationToken),
            await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken));
    }
}
