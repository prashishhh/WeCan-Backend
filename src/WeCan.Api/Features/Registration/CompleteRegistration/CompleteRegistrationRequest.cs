using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.CompleteRegistration;

/// <summary>Request body for <c>POST /api/v1/registration/complete</c>. Unknown fields are rejected.</summary>
/// <param name="Password">
/// 15 to 128 characters for an email or phone sign-up. Left out for a Google or Apple sign-up, which signs in through
/// its provider and is refused a password. Never logged, stored in plain text or returned.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompleteRegistrationRequest(string? Password = null)
{
    /// <summary>Keeps the password out of any log line that formats the request.</summary>
    public override string ToString() => nameof(CompleteRegistrationRequest);
}
