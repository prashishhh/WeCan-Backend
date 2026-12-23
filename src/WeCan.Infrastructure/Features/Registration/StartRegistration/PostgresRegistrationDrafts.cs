using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.StartRegistration;

/// <summary>Stores drafts, challenges and sends in one transaction, serialized per destination.</summary>
internal sealed class PostgresRegistrationDrafts(
    [FromKeyedServices(DependencyInjection.RegistrationDatabase)] NpgsqlDataSource dataSource) : IRegistrationDrafts
{
    public async Task<TimeSpan?> TryCreateAsync(NewRegistration registration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registration);
        // PostgreSQL stores microseconds. Truncate so the stored 24-hour expiry check holds exactly.
        var now = registration.StartedAt.AddTicks(-(registration.StartedAt.UtcTicks % 10));

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Serialize sends per destination so concurrent starts cannot exceed the quota.
        await using (var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(encode(@key, 'hex'), 0))", connection, transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("key", NpgsqlDbType.Bytea) { Value = registration.DestinationKey });
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var previous = new List<DateTimeOffset>();
        await using (var command = new NpgsqlCommand("""
            SELECT sent_at FROM wecan.verification_sends
            WHERE destination_key = @key AND sent_at > @since
            """, connection, transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("key", NpgsqlDbType.Bytea) { Value = registration.DestinationKey });
            command.Parameters.Add(new NpgsqlParameter("since", NpgsqlDbType.TimestampTz) { Value = now - SendQuota.Day });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                previous.Add(await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken));
            }
        }

        if (SendQuota.RetryAfter(previous, now) is { } wait)
        {
            await transaction.RollbackAsync(cancellationToken);
            return wait;
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.pending_registrations (id, method, destination, created_at, expires_at)
            VALUES (@id, @method, @destination, @now, @expires);
            INSERT INTO wecan.verification_challenges
                (id, pending_registration_id, purpose, destination_key, code_verifier, created_at, expires_at)
            VALUES (@challenge, @id, @purpose, @key, @verifier, @now, @codeExpires);
            INSERT INTO wecan.verification_sends (id, destination_key, sent_at) VALUES (@send, @key, @now);
            """, connection, transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = registration.RegistrationId });
            command.Parameters.Add(new NpgsqlParameter("method", NpgsqlDbType.Smallint) { Value = (short)registration.Method });
            command.Parameters.Add(new NpgsqlParameter("destination", NpgsqlDbType.Text) { Value = registration.Destination });
            command.Parameters.Add(new NpgsqlParameter("now", NpgsqlDbType.TimestampTz) { Value = now });
            command.Parameters.Add(new NpgsqlParameter("expires", NpgsqlDbType.TimestampTz)
            {
                Value = now + PendingRegistration.Lifetime
            });
            command.Parameters.Add(new NpgsqlParameter("challenge", NpgsqlDbType.Uuid) { Value = registration.ChallengeId });
            command.Parameters.Add(new NpgsqlParameter("purpose", NpgsqlDbType.Smallint)
            {
                Value = (short)VerificationPurpose.Registration
            });
            command.Parameters.Add(new NpgsqlParameter("key", NpgsqlDbType.Bytea) { Value = registration.DestinationKey });
            command.Parameters.Add(new NpgsqlParameter("verifier", NpgsqlDbType.Bytea) { Value = registration.CodeVerifier });
            command.Parameters.Add(new NpgsqlParameter("codeExpires", NpgsqlDbType.TimestampTz)
            {
                Value = now + OneTimeCode.Lifetime
            });
            command.Parameters.Add(new NpgsqlParameter("send", NpgsqlDbType.Uuid) { Value = Guid.NewGuid() });
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }
}
