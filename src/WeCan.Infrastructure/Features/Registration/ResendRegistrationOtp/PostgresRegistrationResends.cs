using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.ResendRegistrationOtp;

/// <summary>Replaces a draft's challenge in one transaction, serialized per destination.</summary>
internal sealed class PostgresRegistrationResends(
    [FromKeyedServices(DependencyInjection.RegistrationDatabase)] NpgsqlDataSource dataSource) : IRegistrationResends
{
    // A live, unverified registration draft, its method and the destination verifier of its first challenge.
    private const string LiveDraft = """
        SELECT p.method, p.destination, c.destination_key
        FROM wecan.pending_registrations p
        JOIN wecan.verification_challenges c ON c.pending_registration_id = p.id AND c.purpose = @purpose
        WHERE p.id = @id AND p.verified_at IS NULL AND p.expires_at > @now
        ORDER BY c.created_at
        LIMIT 1
        """;

    public async Task<ResendOutcome> TryReplaceChallengeAsync(ReplacementChallenge challenge,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var now = RegistrationSql.Truncate(challenge.RequestedAt);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await ReadLiveDraftAsync(connection, transaction, challenge.RegistrationId, now, cancellationToken)
            is not { } draft)
        {
            return new ResendOutcome.NotFound();
        }

        var key = draft.Key;

        // Re-read under the lock: a concurrent verify may have finished the draft in between.
        await RegistrationSql.LockDestinationAsync(connection, transaction, key, cancellationToken);
        if (await ReadLiveDraftAsync(connection, transaction, challenge.RegistrationId, now, cancellationToken)
            is not { } locked)
        {
            return new ResendOutcome.NotFound();
        }

        if (await RegistrationSql.SendQuotaWaitAsync(connection, transaction, key, now, cancellationToken)
            is { } wait)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new ResendOutcome.RateLimited(wait);
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.verification_challenges SET invalidated_at = @now
            WHERE pending_registration_id = @id AND purpose = @purpose AND invalidated_at IS NULL;
            INSERT INTO wecan.verification_challenges
                (id, pending_registration_id, purpose, destination_key, code_verifier, created_at, expires_at)
            VALUES (@challenge, @id, @purpose, @key, @verifier, @now, @codeExpires);
            INSERT INTO wecan.verification_sends (id, destination_key, sent_at) VALUES (@send, @key, @now);
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, challenge.RegistrationId);
            command.Add("purpose", NpgsqlDbType.Smallint, (short)VerificationPurpose.Registration);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("challenge", NpgsqlDbType.Uuid, challenge.ChallengeId);
            command.Add("key", NpgsqlDbType.Bytea, key);
            command.Add("verifier", NpgsqlDbType.Bytea, challenge.CodeVerifier);
            command.Add("codeExpires", NpgsqlDbType.TimestampTz, now + OneTimeCode.Lifetime);
            command.Add("send", NpgsqlDbType.Uuid, Guid.NewGuid());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new ResendOutcome.Replaced(locked.Method, locked.Destination);
    }

    private static async Task<(RegistrationMethod Method, string Destination, byte[] Key)?> ReadLiveDraftAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid registrationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(LiveDraft, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, registrationId);
        command.Add("purpose", NpgsqlDbType.Smallint, (short)VerificationPurpose.Registration);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return ((RegistrationMethod)await reader.GetFieldValueAsync<short>(0, cancellationToken),
            await reader.GetFieldValueAsync<string>(1, cancellationToken),
            await reader.GetFieldValueAsync<byte[]>(2, cancellationToken));
    }
}
