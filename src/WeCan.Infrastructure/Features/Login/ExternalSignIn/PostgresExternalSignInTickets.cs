using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using NpgsqlTypes;
using Npgsql;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Domain.Features.Login;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.ExternalSignIn;

/// <summary>
/// Stores provider sign-in tickets on the external sign-in role. A ticket is ended by the same statement that reads
/// it, so two requests presenting one ticket cannot both use it.
/// </summary>
internal sealed class PostgresExternalSignInTickets(
    [FromKeyedServices(DependencyInjection.ExternalSignInDatabase)] NpgsqlDataSource dataSource)
    : IExternalSignInTickets
{
    public async Task CreateAsync(NewExternalTicket ticket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.external_sign_in_tickets
                (id, ticket_verifier, request_binding, login_provider, provider_key, email, created_at, expires_at)
            VALUES (@id, @verifier, @binding, @provider, @subject, @email, @now, @expires)
            """);
        command.Add("id", NpgsqlDbType.Uuid, ticket.Id);
        command.Add("verifier", NpgsqlDbType.Bytea, ticket.TicketVerifier);
        command.Add("binding", NpgsqlDbType.Bytea, ticket.RequestBinding);
        command.Add("provider", NpgsqlDbType.Text, ExternalSignInRules.StoredName(ticket.Identity.Provider));
        command.Add("subject", NpgsqlDbType.Text, ticket.Identity.Subject);
        command.Parameters.Add(new NpgsqlParameter("email", NpgsqlDbType.Text)
        {
            Value = (object?)ticket.Identity.VerifiedEmail ?? DBNull.Value
        });
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(ticket.CreatedAt));
        command.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(ticket.ExpiresAt));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ExternalIdentity?> ConsumeAsync(byte[] ticketVerifier, byte[] requestBinding, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticketVerifier);
        ArgumentNullException.ThrowIfNull(requestBinding);

        // The ticket ends whether or not it belongs to this request, so a ticket presented with the wrong request
        // cannot be tried again with another one.
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.external_sign_in_tickets SET used_at = @now
            WHERE ticket_verifier = @verifier AND used_at IS NULL AND expires_at > @now
            RETURNING request_binding, login_provider, provider_key, email
            """);
        command.Add("verifier", NpgsqlDbType.Bytea, ticketVerifier);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)
            || !CryptographicOperations.FixedTimeEquals(
                await reader.GetFieldValueAsync<byte[]>(0, cancellationToken), requestBinding))
        {
            return null;
        }

        var provider = await reader.GetFieldValueAsync<string>(1, cancellationToken) switch
        {
            "Google" => ExternalProvider.Google,
            "Apple" => ExternalProvider.Apple,
            _ => throw new InvalidOperationException("A stored ticket names an unknown provider.")
        };
        return new ExternalIdentity(provider, await reader.GetFieldValueAsync<string>(2, cancellationToken),
            await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetString(3));
    }
}
