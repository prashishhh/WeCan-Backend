using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;

namespace WeCan.Application.Features.Notifications.NotificationList;

/// <summary>The list of notifications inside the app, filled from the events that features leave.</summary>
/// <remarks>
/// A feature saves its event in the transaction of the action, on its own database role. The events are turned into
/// notifications afterwards, so an action never waits for them and none is lost.
/// </remarks>
public interface INotifications
{
    /// <summary>
    /// One page, the newest first, with the number of unread notifications, or null when the account may not use
    /// Discovery. A notification about someone the person no longer deals with is left out.
    /// </summary>
    Task<NotificationPage?> ListAsync(Guid userId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Marks one notification of the person as read. Repeating it changes nothing.</summary>
    Task<NotificationReading> MarkReadAsync(Guid userId, Guid notificationId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Marks the notifications the person has up to the given time as read, and leaves newer ones unread. One that the
    /// list leaves out stays as it is. Returns whether the account may use Discovery.
    /// </summary>
    Task<bool> MarkAllReadAsync(Guid userId, DateTimeOffset until, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Turns the oldest waiting events into notifications, each exactly once. Returns how many events were handled. Only
    /// one server does this at a time, and another one gets 0 meanwhile.
    /// </summary>
    Task<int> DispatchAsync(int most, CancellationToken cancellationToken);

    /// <summary>Removes notifications made before the given time and returns how many.</summary>
    Task<int> RemoveOlderAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

/// <summary>One notification. It names a record and never holds its text.</summary>
/// <param name="Id">The notification.</param>
/// <param name="Kind">What it is about.</param>
/// <param name="Actor">Who caused it, or null when nobody did.</param>
/// <param name="SubjectId">The record it refers to, such as the request.</param>
/// <param name="At">When it happened.</param>
/// <param name="IsRead">Whether the person has read it.</param>
public sealed record Notification(Guid Id, NotificationKind Kind, NotificationActor? Actor, Guid SubjectId,
    DateTimeOffset At, bool IsRead)
{
    /// <summary>The stable code of the kind, as the app reads it.</summary>
    public string Code => NotificationRules.Code(Kind);

    /// <summary>What changed in the activity or event it is about, or null for any other kind.</summary>
    public PlanChanges? Changes { get; init; }

    /// <summary>The stable codes of <see cref="Changes"/>, as the app reads them.</summary>
    public IReadOnlyList<string>? ChangeCodes => Changes is { } changes ? PlanChangeCodes.Codes(changes) : null;
}

/// <summary>The person who caused a notification.</summary>
/// <param name="UserId">The account.</param>
/// <param name="DisplayName">The name shown to others, as it is now.</param>
/// <param name="Photo">
/// Where to open their approved main photo, or null without one and while they do not appear in People for the viewer.
/// </param>
public sealed record NotificationActor(Guid UserId, string DisplayName, PhotoLinks? Photo);

/// <summary>One page of the list.</summary>
/// <param name="Page">The notifications.</param>
/// <param name="Unread">How many of the whole list are unread, counted up to <see cref="NotificationRules.UnreadShown"/>.</param>
public sealed record NotificationPage(Page<Notification> Page, int Unread);

/// <summary>The outcome of marking a notification as read, in the database.</summary>
public enum NotificationReading
{
    /// <summary>It is read, now or already.</summary>
    Done,

    /// <summary>The person has no such notification.</summary>
    NotFound,

    /// <summary>The account may not use Discovery.</summary>
    NotEligible
}
