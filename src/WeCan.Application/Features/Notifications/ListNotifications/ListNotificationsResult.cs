using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Notifications.ListNotifications;

/// <summary>The outcome of listing notifications. Contains no HTTP types.</summary>
public abstract record ListNotificationsResult
{
    private ListNotificationsResult() { }

    /// <summary>One page of the list, the newest first.</summary>
    public sealed record Found(Page<Notification> Page, int Unread) : ListNotificationsResult;

    /// <summary>The cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListNotificationsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListNotificationsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListNotificationsResult;
}
