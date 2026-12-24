using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>Idempotency records for registration sends. Concurrent claims of one key are resolved by the primary key.</summary>
internal sealed class PostgresRegistrationIdempotency(
    [FromKeyedServices(DependencyInjection.RegistrationDatabase)] NpgsqlDataSource dataSource)
    : IRegistrationIdempotency
{
    public async Task<IdempotencyClaim> ClaimAsync(byte[] keyVerifier, byte[] requestFingerprint, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestFingerprint);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        // Takes a free key, or one whose record expired or whose request was abandoned. Otherwise changes nothing.
        await using (var claim = new NpgsqlCommand("""
            INSERT INTO wecan.registration_idempotency (key_verifier, request_fingerprint, claimed_at, expires_at)
            VALUES (@key, @fingerprint, @now, @expires)
            ON CONFLICT (key_verifier) DO UPDATE
            SET request_fingerprint = excluded.request_fingerprint, claimed_at = excluded.claimed_at,
                expires_at = excluded.expires_at, registration_id = NULL, masked_destination = NULL, delivery_channel = NULL,
                code_expires_at = NULL, resend_available_at = NULL
            WHERE registration_idempotency.expires_at <= @now
               OR (registration_idempotency.registration_id IS NULL
                   AND registration_idempotency.claimed_at <= @abandoned)
            RETURNING true
            """, connection))
        {
            claim.Add("key", NpgsqlDbType.Bytea, keyVerifier);
            claim.Add("fingerprint", NpgsqlDbType.Bytea, requestFingerprint);
            claim.Add("now", NpgsqlDbType.TimestampTz, now);
            claim.Add("expires", NpgsqlDbType.TimestampTz, now + IdempotencyKey.Retention);
            claim.Add("abandoned", NpgsqlDbType.TimestampTz, now - IdempotencyKey.AbandonedAfter);
            if (await claim.ExecuteScalarAsync(cancellationToken) is true)
            {
                return new IdempotencyClaim.Claimed();
            }
        }

        await using var read = new NpgsqlCommand("""
            SELECT request_fingerprint, registration_id, masked_destination, code_expires_at, resend_available_at,
                   delivery_channel
            FROM wecan.registration_idempotency WHERE key_verifier = @key
            """, connection);
        read.Add("key", NpgsqlDbType.Bytea, keyVerifier);
        await using var reader = await read.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            // Released between the two statements. The client retries.
            return new IdempotencyClaim.Running();
        }

        if (!CryptographicOperations.FixedTimeEquals(
                await reader.GetFieldValueAsync<byte[]>(0, cancellationToken), requestFingerprint))
        {
            return new IdempotencyClaim.Conflict();
        }

        if (await reader.IsDBNullAsync(1, cancellationToken))
        {
            return new IdempotencyClaim.Running();
        }

        // Records completed before migration 013 have no channel. Only email sign-up existed then.
        var channel = await reader.IsDBNullAsync(5, cancellationToken)
            ? DeliveryChannel.Email
            : (DeliveryChannel)await reader.GetFieldValueAsync<short>(5, cancellationToken);
        return new IdempotencyClaim.Completed(new AcceptedSend(
            await reader.GetFieldValueAsync<Guid>(1, cancellationToken),
            await reader.GetFieldValueAsync<string>(2, cancellationToken),
            channel,
            await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken),
            await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken)));
    }

    public async Task CompleteAsync(byte[] keyVerifier, AcceptedSend send, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(send);
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.registration_idempotency
            SET registration_id = @id, masked_destination = @masked, delivery_channel = @channel,
                code_expires_at = @codeExpires, resend_available_at = @resendAt
            WHERE key_verifier = @key AND registration_id IS NULL
            """);
        command.Add("key", NpgsqlDbType.Bytea, keyVerifier);
        command.Add("id", NpgsqlDbType.Uuid, send.RegistrationId);
        command.Add("masked", NpgsqlDbType.Text, send.MaskedDestination);
        command.Add("channel", NpgsqlDbType.Smallint, (short)send.Channel);
        command.Add("codeExpires", NpgsqlDbType.TimestampTz, send.CodeExpiresAt);
        command.Add("resendAt", NpgsqlDbType.TimestampTz, send.ResendAvailableAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ReleaseAsync(byte[] keyVerifier, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "DELETE FROM wecan.registration_idempotency WHERE key_verifier = @key AND registration_id IS NULL");
        command.Add("key", NpgsqlDbType.Bytea, keyVerifier);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
