using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Login.VerifyPasswordResetOtp;

/// <summary>Request body for <c>POST /api/v1/password-reset/verify-otp</c>. Unknown fields are rejected.</summary>
/// <param name="ResetId">The identifier returned by start.</param>
/// <param name="Otp">The six-digit code as a string, keeping leading zeros.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VerifyPasswordResetOtpRequest(
    [property: JsonRequired] Guid ResetId,
    [property: JsonRequired] string Otp)
{
    /// <summary>Keeps the code out of any log line that formats the request.</summary>
    public override string ToString() => nameof(VerifyPasswordResetOtpRequest);
}
