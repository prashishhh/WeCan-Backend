using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.RedeemRegistrationHandoff;

/// <summary>
/// Request body for <c>POST /api/v1/registration/provider-handoff</c>. Unknown fields are rejected.
/// </summary>
/// <param name="RegistrationCode">The <c>registration_code</c> the sign-in page sent to the app's return address.</param>
/// <param name="CodeVerifier">The PKCE verifier of the authorization request that the app started.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RedeemRegistrationHandoffRequest(
    [property: JsonRequired] string RegistrationCode,
    [property: JsonRequired] string CodeVerifier)
{
    /// <summary>Keeps both secrets out of any log line that formats the request.</summary>
    public override string ToString() => nameof(RedeemRegistrationHandoffRequest);
}
