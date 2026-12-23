namespace WeCan.Api.Features.Registration.RedeemRegistrationHandoff;

/// <summary>The registration token for a Google or Apple sign-up, which continues at personal details.</summary>
/// <param name="Status">Always <c>verified</c>: the provider has confirmed the person.</param>
/// <param name="NextStep">Always <c>resumeRegistration</c>: the app reads the progress to find the next step.</param>
/// <param name="RegistrationToken">Bearer token for the remaining registration steps only.</param>
/// <param name="TokenExpiresAt">When the token stops working, in UTC.</param>
/// <param name="DraftExpiresAt">When the draft expires, in UTC. Never extended.</param>
public sealed record RedeemRegistrationHandoffResponse(
    string Status,
    string NextStep,
    string RegistrationToken,
    DateTime TokenExpiresAt,
    DateTime DraftExpiresAt)
{
    /// <summary>Keeps the token out of any log line that formats the response.</summary>
    public override string ToString() => nameof(RedeemRegistrationHandoffResponse);
}
