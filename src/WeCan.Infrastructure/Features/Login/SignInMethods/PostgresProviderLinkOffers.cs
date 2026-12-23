using Microsoft.Extensions.DependencyInjection;
using NpgsqlTypes;
using Npgsql;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Domain.Features.Login;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.SignInMethods;

/// <summary>
/// Stores link offers on the external sign-in role, which may create offers but never read, end or accept them.
/// </summary>
internal sealed class PostgresProviderLinkOffers(
    [FromKeyedServices(DependencyInjection.ExternalSignInDatabase)] NpgsqlDataSource dataSource) : IProviderLinkOffers
{
    public async Task CreateAsync(NewLinkOffer offer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offer);
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.provider_link_offers
                (id, offer_verifier, request_binding, login_provider, provider_key, email_lookup, created_at,
                 expires_at)
            VALUES (@id, @verifier, @binding, @provider, @subject, @lookup, @now, @expires)
            """);
        command.Add("id", NpgsqlDbType.Uuid, offer.Id);
        command.Add("verifier", NpgsqlDbType.Bytea, offer.OfferVerifier);
        command.Add("binding", NpgsqlDbType.Bytea, offer.RequestBinding);
        command.Add("provider", NpgsqlDbType.Text, ExternalSignInRules.StoredName(offer.Provider));
        command.Add("subject", NpgsqlDbType.Text, offer.Subject);
        command.Add("lookup", NpgsqlDbType.Text, offer.EmailLookup);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(offer.CreatedAt));
        command.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(offer.ExpiresAt));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
