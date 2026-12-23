using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Login.CompletePasswordReset;

/// <summary>Request body for <c>POST /api/v1/password-reset/complete</c>. Unknown fields are rejected.</summary>
/// <param name="ResetToken">The token from verify-otp.</param>
/// <param name="Password">The new password, 15 to 128 characters. Never logged, stored in plain text or returned.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompletePasswordResetRequest(
    [property: JsonRequired] string ResetToken,
    [property: JsonRequired] string Password)
{
    /// <summary>Keeps the token and the password out of any log line that formats the request.</summary>
    public override string ToString() => nameof(CompletePasswordResetRequest);
}
