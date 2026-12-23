using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Login.StartPasswordReset;

/// <summary>Request body for <c>POST /api/v1/password-reset/start</c>. Unknown fields are rejected.</summary>
/// <param name="Login">The email address or international phone number the person signs in with.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartPasswordResetRequest([property: JsonRequired] string Login)
{
    /// <summary>Keeps the contact out of any log line that formats the request.</summary>
    public override string ToString() => nameof(StartPasswordResetRequest);
}
