using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Notifications.SaveNotificationSettings;

/// <summary>Which alerts the caller wants on their phones. Every switch is required.</summary>
/// <param name="Messages">New chat messages.</param>
/// <param name="Requests">Others who ask to connect, to join or to be accepted.</param>
/// <param name="Invitations">Invitations by others.</param>
/// <param name="Answers">The answers to the caller's own requests.</param>
/// <param name="Changes">Changed and cancelled plans.</param>
/// <param name="Reminders">The reminder before a plan starts.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveNotificationSettingsRequest(bool? Messages = null, bool? Requests = null,
    bool? Invitations = null, bool? Answers = null, bool? Changes = null, bool? Reminders = null);
