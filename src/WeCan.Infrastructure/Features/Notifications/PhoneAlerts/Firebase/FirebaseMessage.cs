using System.Globalization;
using System.Text.Json.Serialization;
using WeCan.Application.Features.Notifications.PhoneAlerts;

namespace WeCan.Infrastructure.Features.Notifications.PhoneAlerts.Firebase;

/// <summary>An alert in the form that Firebase takes (<c>projects.messages.send</c>).</summary>
/// <remarks>
/// A second alert of the same kind about the same record replaces the first on the phone, on iPhones through the
/// collapse identifier and on Android through the tag.
/// </remarks>
internal sealed record FirebaseMessage([property: JsonPropertyName("message")] FirebaseMessage.Body Message)
{
    public static FirebaseMessage From(AlertMessage alert, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var same = alert.SubjectId is { } subject ? $"{alert.Type}:{subject:N}" : alert.Type;
        var left = Math.Max(0, (long)(alert.ExpiresAt - now).TotalSeconds);
        return new FirebaseMessage(new Body(alert.RegistrationId, new Shown(alert.Text.Title, alert.Text.Body),
            new Opened(alert.Type, alert.SubjectId?.ToString("D"), alert.NotificationId?.ToString("D")),
            new Android("HIGH", string.Create(CultureInfo.InvariantCulture, $"{left}s"),
                new AndroidShown(alert.Group, same)),
            new Apple(new AppleHeaders("alert", "10", same,
                    alert.ExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
                new ApplePayload(new Aps("default", alert.Group)))));
    }

    internal sealed record Body(
        [property: JsonPropertyName("fid")] string InstallationId,
        [property: JsonPropertyName("notification")] Shown Notification,
        [property: JsonPropertyName("data")] Opened Data,
        [property: JsonPropertyName("android")] Android Android,
        [property: JsonPropertyName("apns")] Apple Apns);

    internal sealed record Shown(
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("body")] string Body);

    /// <summary>
    /// What the app needs to open the right screen and to mark the notification as read. Firebase takes no null, so
    /// what is missing is left out.
    /// </summary>
    internal sealed record Opened(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("subjectId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? SubjectId,
        [property: JsonPropertyName("notificationId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? NotificationId);

    internal sealed record Android(
        [property: JsonPropertyName("priority")] string Priority,
        [property: JsonPropertyName("ttl")] string TimeToLive,
        [property: JsonPropertyName("notification")] AndroidShown Notification);

    internal sealed record AndroidShown(
        [property: JsonPropertyName("channel_id")] string Channel,
        [property: JsonPropertyName("tag")] string Tag);

    internal sealed record Apple(
        [property: JsonPropertyName("headers")] AppleHeaders Headers,
        [property: JsonPropertyName("payload")] ApplePayload Payload);

    internal sealed record AppleHeaders(
        [property: JsonPropertyName("apns-push-type")] string PushType,
        [property: JsonPropertyName("apns-priority")] string Priority,
        [property: JsonPropertyName("apns-collapse-id")] string CollapseId,
        [property: JsonPropertyName("apns-expiration")] string Expiration);

    internal sealed record ApplePayload([property: JsonPropertyName("aps")] Aps Aps);

    internal sealed record Aps(
        [property: JsonPropertyName("sound")] string Sound,
        [property: JsonPropertyName("thread-id")] string Thread);
}
