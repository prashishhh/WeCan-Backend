namespace WeCan.Application.Features.Registration.RedeemRegistrationHandoff;

/// <summary>Input for exchanging a provider sign-up's one-time code for a registration token.</summary>
/// <param name="Code">The <c>registration_code</c> the app received at its return address.</param>
/// <param name="CodeVerifier">The PKCE verifier of the authorization request that led to the code.</param>
public sealed record RedeemRegistrationHandoffCommand(string? Code, string? CodeVerifier)
{
    /// <summary>Keeps both secrets out of any log line that formats the command.</summary>
    public override string ToString() => nameof(RedeemRegistrationHandoffCommand);
}
