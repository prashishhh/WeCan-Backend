using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Login.CompleteSessionConfirmation;

/// <summary>
/// The code from the sign-in page and the app's proof that it opened the page. Unknown fields are rejected.
/// </summary>
/// <param name="ConfirmationCode">The <c>confirmation_code</c> the page sent to the app's return address.</param>
/// <param name="CodeVerifier">The PKCE verifier of the authorization request that opened the page.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompleteSessionConfirmationRequest(
    [property: JsonRequired] string ConfirmationCode,
    [property: JsonRequired] string CodeVerifier)
{
    /// <summary>Keeps both secrets out of any log line that formats the request.</summary>
    public override string ToString() => nameof(CompleteSessionConfirmationRequest);
}
