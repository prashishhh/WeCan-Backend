namespace WeCan.Application.Features.Login.SignInMethods;

/// <summary>
/// Stores the offer to link a provider identity to the account that already has its verified address. Only a keyed
/// verifier of each offer is stored. The offer is accepted, at most once, by <see cref="IProviderLinks"/>.
/// </summary>
public interface IProviderLinkOffers
{
    /// <summary>Stores a new offer.</summary>
    Task CreateAsync(NewLinkOffer offer, CancellationToken cancellationToken);
}

/// <summary>A link offer to store.</summary>
/// <param name="Id">The offer row identifier.</param>
/// <param name="OfferVerifier">The keyed verifier stored in place of the offer.</param>
/// <param name="RequestBinding">A digest of the authorization request the offer belongs to.</param>
/// <param name="Provider">The provider that confirmed the identity.</param>
/// <param name="Subject">The provider's subject identifier.</param>
/// <param name="EmailLookup">The normalized address that matched an account.</param>
/// <param name="CreatedAt">When the offer was made.</param>
/// <param name="ExpiresAt">When the offer stops working.</param>
public sealed record NewLinkOffer(Guid Id, byte[] OfferVerifier, byte[] RequestBinding,
    Domain.Features.Login.ExternalProvider Provider, string Subject, string EmailLookup, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt)
{
    /// <summary>Keeps the identity and address out of any log line that formats the offer.</summary>
    public override string ToString() => nameof(NewLinkOffer);
}
