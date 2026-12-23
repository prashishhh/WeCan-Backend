namespace WeCan.Api.Features.Login.VerifyPasswordResetOtp;

/// <summary>Response for a correct reset code.</summary>
/// <param name="ResetToken">Single-use token that sets the new password. Valid for ten minutes.</param>
/// <param name="TokenExpiresAt">When the token stops working, in UTC.</param>
/// <param name="NextStep">Always <c>setPassword</c>.</param>
public sealed record VerifyPasswordResetOtpResponse(string ResetToken, DateTime TokenExpiresAt, string NextStep)
{
    /// <summary>Keeps the token out of any log line that formats the response.</summary>
    public override string ToString() => nameof(VerifyPasswordResetOtpResponse);
}
