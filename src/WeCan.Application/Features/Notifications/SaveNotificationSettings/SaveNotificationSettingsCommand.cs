namespace WeCan.Application.Features.Notifications.SaveNotificationSettings;

/// <summary>The switches as the app sent them.</summary>
/// <param name="Messages">New chat messages.</param>
/// <param name="Requests">Others who ask to connect, to join or to be accepted.</param>
/// <param name="Invitations">Invitations by others.</param>
/// <param name="Answers">The answers to the caller's own requests.</param>
/// <param name="Changes">Changed and cancelled plans.</param>
/// <param name="Reminders">The reminder before a plan starts.</param>
public sealed record SaveNotificationSettingsCommand(bool? Messages, bool? Requests, bool? Invitations, bool? Answers,
    bool? Changes, bool? Reminders)
{
    /// <summary>The first switch that is missing, as the contract names it, or null when all are there.</summary>
    internal string? Missing =>
        Messages is null ? "messages"
        : Requests is null ? "requests"
        : Invitations is null ? "invitations"
        : Answers is null ? "answers"
        : Changes is null ? "changes"
        : Reminders is null ? "reminders"
        : null;
}
