using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.SignInMethods;

/// <summary>
/// Adds, lists and removes the Google and Apple identities linked to an account. Each change runs in one
/// transaction that also records its security event.
/// </summary>
public interface IProviderLinks
{
    /// <summary>
    /// Ends a live offer for this authorization request and links its identity to <paramref name="userId"/>, when that
    /// account is active, still has the address the offer matched, has no link for that provider yet, and the identity
    /// is linked to no account. The offer ends whether or not the link is made.
    /// </summary>
    /// <param name="userId">The account whose password was just entered.</param>
    /// <param name="offerVerifier">The keyed verifier of the offer from the browser.</param>
    /// <param name="requestBinding">The digest of the current authorization request.</param>
    /// <param name="now">When the password was accepted.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    Task<LinkOfferOutcome> AcceptOfferAsync(Guid userId, byte[] offerVerifier, byte[] requestBinding,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Returns the sign-in methods of an active account, or null when the account is not active.</summary>
    Task<AccountSignInMethods?> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the account's link to <paramref name="provider"/>, when the calling session signed in since
    /// <paramref name="signedInSince"/> and the account keeps another way to sign in.
    /// </summary>
    /// <param name="userId">The calling account.</param>
    /// <param name="sessionId">The calling session.</param>
    /// <param name="provider">The provider to unlink.</param>
    /// <param name="signedInSince">The earliest sign-in time that counts as recent.</param>
    /// <param name="now">When the request arrived.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    Task<UnlinkOutcome> UnlinkAsync(Guid userId, Guid sessionId, ExternalProvider provider,
        DateTimeOffset signedInSince, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>The ways an account can sign in.</summary>
/// <param name="HasPassword">Whether the account has a password.</param>
/// <param name="Providers">The linked providers, in a fixed order: Google, then Apple.</param>
public sealed record AccountSignInMethods(bool HasPassword, IReadOnlyList<ExternalProvider> Providers);

/// <summary>What accepting a link offer did.</summary>
public abstract record LinkOfferOutcome
{
    private LinkOfferOutcome() { }

    /// <summary>The identity is now linked to the account.</summary>
    /// <param name="Provider">The linked provider.</param>
    /// <param name="Email">The account's email address, for the notice.</param>
    public sealed record Linked(ExternalProvider Provider, string? Email) : LinkOfferOutcome
    {
        /// <summary>Keeps the address out of any log line that formats the outcome.</summary>
        public override string ToString() => nameof(Linked);
    }

    /// <summary>
    /// Nothing was linked: the offer was unknown, used, expired or for another request, or the account did not
    /// qualify. The sign-in itself goes on.
    /// </summary>
    public sealed record NotLinked : LinkOfferOutcome;
}

/// <summary>What removing a provider link did.</summary>
public abstract record UnlinkOutcome
{
    private UnlinkOutcome() { }

    /// <summary>The link was removed.</summary>
    /// <param name="Email">The account's email address, for the notice, if it has one.</param>
    public sealed record Unlinked(string? Email) : UnlinkOutcome
    {
        /// <summary>Keeps the address out of any log line that formats the outcome.</summary>
        public override string ToString() => nameof(Unlinked);
    }

    /// <summary>The account has no link to that provider.</summary>
    public sealed record NotLinked : UnlinkOutcome;

    /// <summary>The link is the account's only way to sign in, so it stays.</summary>
    public sealed record LastMethod : UnlinkOutcome;

    /// <summary>The calling session signed in too long ago. Signing in again allows the change.</summary>
    public sealed record SignInTooOld : UnlinkOutcome;

    /// <summary>The account is not active, or the session has ended.</summary>
    public sealed record Unavailable : UnlinkOutcome;
}
