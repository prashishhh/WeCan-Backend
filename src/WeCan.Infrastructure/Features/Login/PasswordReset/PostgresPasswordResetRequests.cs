using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Login.StartPasswordReset;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.PasswordReset;

/// <summary>
/// Stores password reset requests on the password reset role, in one transaction serialized per contact with the
/// sign-up stores, so both flows share one send history and one quota per address or number.
/// </summary>
/// <remarks>
/// After the lock and the quota check, a single statement counts the send, records the event and, only when an
/// active account has the contact, ends its earlier codes and stores the new one. A request without an account
/// therefore makes the same round trips as one with an account.
/// </remarks>
internal sealed class PostgresPasswordResetRequests(
    [FromKeyedServices(DependencyInjection.PasswordResetDatabase)] NpgsqlDataSource dataSource)
    : IPasswordResetRequests
{
    // Only a confirmed contact of an account that is not deleted. Its owner may need a new password to keep or reactivate
    // it, and a suspended or banned person proves with the code who they are. Both columns are unique, so at most one
    // account matches.
    private const string ByEmail = """
        SELECT id, email AS address FROM wecan.users
        WHERE normalized_email = @lookup AND email_confirmed AND status IN (1, 2, 3, 4, 6)
        """;

    private const string ByPhone = """
        SELECT id, phone_number AS address FROM wecan.users
        WHERE phone_number = @lookup AND phone_number_confirmed AND status IN (1, 2, 3, 4, 6)
        """;

    private static readonly string EmailRequest = RequestFor(ByEmail);

    private static readonly string PhoneRequest = RequestFor(ByPhone);

    public async Task<ResetRequestOutcome> CreateAsync(NewPasswordReset request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = RegistrationSql.Truncate(request.RequestedAt);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await RegistrationSql.LockDestinationAsync(connection, transaction, request.DestinationKey, cancellationToken);
        if (await RegistrationSql.SendQuotaWaitAsync(connection, transaction, request.DestinationKey, now,
                cancellationToken) is { } wait)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new ResetRequestOutcome.RateLimited(wait);
        }

        string? address;
        await using (var command = new NpgsqlCommand(
                         request.Channel == DeliveryChannel.WhatsApp ? PhoneRequest : EmailRequest,
                         connection, transaction))
        {
            command.Add("lookup", NpgsqlDbType.Text, request.LookupKey);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("purpose", NpgsqlDbType.Smallint, (short)VerificationPurpose.Recovery);
            command.Add("reset", NpgsqlDbType.Uuid, request.ResetId);
            command.Add("destination", NpgsqlDbType.Bytea, request.DestinationKey);
            command.Add("verifier", NpgsqlDbType.Bytea, request.CodeVerifier);
            command.Add("expires", NpgsqlDbType.TimestampTz, now + PasswordResetRules.CodeLifetime);
            command.Add("send", NpgsqlDbType.Uuid, Guid.NewGuid());
            command.Add("event", NpgsqlDbType.Uuid, Guid.CreateVersion7());
            command.Add("type", NpgsqlDbType.Text, LoginEvents.PasswordResetRequested);
            address = await command.ExecuteScalarAsync(cancellationToken) as string;
        }

        await transaction.CommitAsync(cancellationToken);
        return address is null ? new ResetRequestOutcome.NoAccount() : new ResetRequestOutcome.ForAccount(address);
    }

    // Data-modifying parts of a WITH run exactly once, whether or not the final SELECT reads them. The account query
    // is one of the two constants above, never input.
    private static string RequestFor(string account) => $"""
        WITH account AS ({account}),
        ended AS (
            UPDATE wecan.verification_challenges SET invalidated_at = @now
            WHERE user_id = (SELECT id FROM account) AND purpose = @purpose AND invalidated_at IS NULL
        ),
        created AS (
            INSERT INTO wecan.verification_challenges
                (id, user_id, purpose, destination_key, code_verifier, created_at, expires_at)
            SELECT @reset, id, @purpose, @destination, @verifier, @now, @expires FROM account
        ),
        sent AS (
            INSERT INTO wecan.verification_sends (id, destination_key, sent_at) VALUES (@send, @destination, @now)
        ),
        recorded AS (
            INSERT INTO wecan.user_security_events (id, user_id, event_type, created_at)
            VALUES (@event, (SELECT id FROM account), @type, @now)
        )
        SELECT address FROM account
        """;
}
