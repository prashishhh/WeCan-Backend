using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Users.ReceiveAppleNotification;

/// <summary>
/// Request body Apple posts to <c>POST /api/v1/apple/notifications</c>. Apple may add fields, so unknown ones are
/// ignored.
/// </summary>
/// <param name="Payload">The notification, a token signed by Apple.</param>
public sealed record AppleNotificationRequest(string? Payload)
{
    /// <summary>Keeps the token out of any log line that formats the request.</summary>
    public override string ToString() => nameof(AppleNotificationRequest);
}
