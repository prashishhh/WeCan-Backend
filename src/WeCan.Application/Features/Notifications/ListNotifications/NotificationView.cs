using WeCan.Application.Features.Notifications.NotificationList;

namespace WeCan.Application.Features.Notifications.ListNotifications;

/// <summary>A notification as its recipient sees it now.</summary>
/// <param name="Notification">What happened.</param>
/// <param name="Subject">
/// The plan, community or listing it is about, or null when it is about something else or the recipient may not see it.
/// </param>
public sealed record NotificationView(Notification Notification, NotificationSubject? Subject);
