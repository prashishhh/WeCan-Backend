using WeCan.Application.Features.Notifications.Phones;

namespace WeCan.Api.Features.Notifications.GetNotificationSettings;

/// <summary>Which alerts the caller wants on their phones.</summary>
/// <param name="Messages">New chat messages.</param>
/// <param name="Requests">Others who ask to connect, to join or to be accepted.</param>
/// <param name="Invitations">Invitations by others.</param>
/// <param name="Answers">The answers to the caller's own requests.</param>
/// <param name="Changes">Changed and cancelled plans.</param>
/// <param name="Reminders">The reminder before a plan starts.</param>
public sealed record NotificationSettingsResponse(bool Messages, bool Requests, bool Invitations, bool Answers,
    bool Changes, bool Reminders)
{
    internal static NotificationSettingsResponse From(AlertSettings settings) =>
        new(settings.Messages, settings.Requests, settings.Invitations, settings.Answers, settings.Changes,
            settings.Reminders);
}
