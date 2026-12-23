namespace WeCan.Application.Features.Login.VerifyPasswordResetOtp;

/// <summary>A reset code typed by the person.</summary>
/// <param name="ResetId">The identifier from the start response.</param>
/// <param name="Otp">The six-digit code.</param>
public sealed record VerifyPasswordResetOtpCommand(Guid ResetId, string? Otp)
{
    /// <summary>Keeps the code out of any log line that formats the command.</summary>
    public override string ToString() => nameof(VerifyPasswordResetOtpCommand);
}
