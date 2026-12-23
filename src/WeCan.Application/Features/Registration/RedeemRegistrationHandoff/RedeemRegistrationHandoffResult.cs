namespace WeCan.Application.Features.Registration.RedeemRegistrationHandoff;

/// <summary>The result of redeeming a provider sign-up handoff code.</summary>
public abstract record RedeemRegistrationHandoffResult
{
    private RedeemRegistrationHandoffResult() { }

    /// <summary>The code and verifier matched. The token works on the remaining registration steps.</summary>
    public sealed record Redeemed(string RegistrationToken, DateTimeOffset TokenExpiresAt,
        DateTimeOffset DraftExpiresAt) : RedeemRegistrationHandoffResult
    {
        /// <summary>Keeps the token out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Redeemed);
    }

    /// <summary>The code is unknown, used or expired, or the verifier does not match. Nothing was issued.</summary>
    public sealed record Rejected : RedeemRegistrationHandoffResult;

    /// <summary>The code or verifier is malformed. Nothing was looked up.</summary>
    public sealed record Invalid : RedeemRegistrationHandoffResult;
}
