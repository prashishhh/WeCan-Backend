using WeCan.Application.Features.Login.SignIn;

namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>Input for finishing a Google or Apple sign-in at the authorization request that started it.</summary>
/// <param name="Ticket">The ticket from the browser's cookie.</param>
/// <param name="RequestBinding">The digest of the current authorization request.</param>
/// <param name="CodeChallenge">The request's PKCE S256 challenge, which binds a sign-up handoff code to the app.</param>
/// <param name="Device">The client, scopes and device kind of the request.</param>
/// <param name="OfferBinding">
/// The digest of the authorization request's client, return address, state and PKCE challenge. A link offer is bound
/// to it, because the password that accepts the offer is posted to the same request without its query string.
/// </param>
public sealed record ExternalSignInCommand(string? Ticket, byte[] RequestBinding, string? CodeChallenge,
    SignInDevice Device, byte[] OfferBinding)
{
    /// <summary>Keeps the ticket out of any log line that formats the command.</summary>
    public override string ToString() => nameof(ExternalSignInCommand);
}
