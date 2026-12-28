using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Notifications.MarkNotificationsRead;

/// <summary>Up to when the caller's notifications are read.</summary>
/// <param name="Until">The createdAt of the newest notification the app has shown. Newer ones stay unread.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MarkNotificationsReadRequest(DateTimeOffset? Until = null);
