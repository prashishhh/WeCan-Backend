namespace WeCan.Application.Features.Login.CompleteGoogleSignIn;

/// <summary>
/// Google's answer for one sign-in, after the token server's client validated it: the ID token's signature, issuer,
/// audience, lifetime and nonce, and the state that ties it to this browser.
/// </summary>
/// <param name="Subject">Google's <c>sub</c> claim, its stable identifier for the person.</param>
/// <param name="Email">Google's <c>email</c> claim, or null.</param>
/// <param name="EmailVerified">Whether Google's <c>email_verified</c> claim is true.</param>
/// <param name="RequestBinding">The digest of the authorization request that started the sign-in.</param>
public sealed record CompleteGoogleSignInCommand(string? Subject, string? Email, bool EmailVerified,
    byte[] RequestBinding)
{
    /// <summary>Keeps the identifier and address out of any log line that formats the command.</summary>
    public override string ToString() => nameof(CompleteGoogleSignInCommand);
}
