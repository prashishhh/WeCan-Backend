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
        var now = RegistrationSql.Truncate(registration.StartedAt);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await RegistrationSql.LockDestinationAsync(connection, transaction, registration.DestinationKey,
            cancellationToken);
        if (await RegistrationSql.SendQuotaWaitAsync(connection, transaction, registration.DestinationKey, now,
                cancellationToken) is { } wait)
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
            command.Add("id", NpgsqlDbType.Uuid, registration.RegistrationId);
            command.Add("method", NpgsqlDbType.Smallint, (short)registration.Method);
            command.Add("destination", NpgsqlDbType.Text, registration.Destination);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("expires", NpgsqlDbType.TimestampTz, now + PendingRegistration.Lifetime);
            command.Add("challenge", NpgsqlDbType.Uuid, registration.ChallengeId);
            command.Add("purpose", NpgsqlDbType.Smallint, (short)VerificationPurpose.Registration);
            command.Add("key", NpgsqlDbType.Bytea, registration.DestinationKey);
            command.Add("verifier", NpgsqlDbType.Bytea, registration.CodeVerifier);
            command.Add("codeExpires", NpgsqlDbType.TimestampTz, now + OneTimeCode.Lifetime);
            command.Add("send", NpgsqlDbType.Uuid, Guid.NewGuid());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, RegistrationEvents.Started, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }
}
