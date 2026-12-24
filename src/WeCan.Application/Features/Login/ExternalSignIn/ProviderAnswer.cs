namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>
/// A provider's answer for one sign-in, after the token server's client validated it: the identity token's
/// signature, issuer, audience, lifetime and nonce, and the state that ties it to this browser.
/// </summary>
/// <param name="Subject">The provider's <c>sub</c> claim, its stable identifier for the person.</param>
/// <param name="Email">The provider's <c>email</c> claim, or null.</param>
/// <param name="EmailVerified">Whether the provider's <c>email_verified</c> claim is true.</param>
/// <param name="RequestBinding">The digest of the authorization request that started the sign-in.</param>
/// <param name="RefreshToken">
/// The refresh token from the provider's token response, or null. Kept for Apple only, encrypted, so that WeCan's
/// access can be revoked when the account is deleted.
/// </param>
public sealed record ProviderAnswer(string? Subject, string? Email, bool EmailVerified, byte[] RequestBinding,
    string? RefreshToken = null)
{
    /// <summary>Keeps the identifier and address out of any log line that formats the answer.</summary>
    public override string ToString() => nameof(ProviderAnswer);
}

/// <summary>The result of accepting a provider's answer.</summary>
public abstract record ProviderAnswerResult
{
    private ProviderAnswerResult() { }

    /// <summary>
    /// The answer is stored. The browser carries <paramref name="Ticket"/> back to the authorization request.
    /// </summary>
    public sealed record Accepted(string Ticket, DateTimeOffset ExpiresAt) : ProviderAnswerResult
    {
        /// <summary>Keeps the ticket out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Accepted);
    }

    /// <summary>The answer lacks a usable identifier. Nothing was stored.</summary>
    public sealed record Invalid : ProviderAnswerResult;
}
