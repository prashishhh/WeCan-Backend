using WeCan.Api.Features.Media;
using WeCan.Application.Features.Notifications.ListNotifications;
using WeCan.Application.Features.Notifications.NotificationList;

namespace WeCan.Api.Features.Notifications.ListNotifications;

/// <summary>One page of the caller's notifications.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="UnreadCount">How many of the whole list are unread. The count stops at 100.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record NotificationListResponse(IReadOnlyList<NotificationResponse> Items, int UnreadCount,
    string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static NotificationListResponse From(ListNotificationsResult.Found found) => new(
        [.. found.Page.Items.Select(item => From(item.Notification, item.Subject))],
        found.Unread, found.Page.Next?.Encode());

    private static NotificationResponse From(Notification item, NotificationSubject? subject) => new(item.Id, item.Code,
        item.Actor is { } actor
            ? new NotificationActorResponse(actor.UserId, actor.DisplayName,
                actor.Photo is { } photo ? PhotoLinksResponse.From(photo) : null)
            : null,
        item.SubjectId, item.At, item.IsRead,
        subject is null ? null : new NotificationSubjectResponse(subject.Type, subject.Id, subject.Title),
        item.ChangeCodes);
}

/// <summary>One notification. It never holds the text of a message or request.</summary>
/// <param name="NotificationId">Its identifier.</param>
/// <param name="Type">What happened: connection_requested, connection_accepted, connection_matched, message_received, report_reviewed, warning_received, content_removed, photo_approved, photo_refused, now_invitation_received, now_invitation_accepted, now_ending, now_plan_cancelled, activity_requested, activity_accepted, activity_declined, activity_changed, activity_cancelled, activity_reminder, activity_invited, community_approved, community_refused, community_requested, community_accepted, community_invited, community_role_changed or community_replied. The app ignores a type it does not know.</param>
/// <param name="Actor">Who caused it, or null when nobody did.</param>
/// <param name="SubjectId">The request, connection, conversation, plan, post, report or account notice it is about.</param>
/// <param name="CreatedAt">When it happened, in UTC.</param>
/// <param name="Read">Whether the caller has read it.</param>
/// <param name="Subject">
/// The activity, community, event or opportunity it is about. Null when the caller may not see it now, without a reason,
/// and when it is about something else.
/// </param>
/// <param name="Changes">
/// For activity_changed and event_changed, what changed since the caller last read about it: time, place, link or details,
/// which stands for the title, description and category. Null for any other type and for older notifications.
/// </param>
public sealed record NotificationResponse(Guid NotificationId, string Type, NotificationActorResponse? Actor,
    Guid SubjectId, DateTimeOffset CreatedAt, bool Read, NotificationSubjectResponse? Subject,
    IReadOnlyList<string>? Changes);

/// <summary>The person who caused a notification.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="Photo">
/// Their approved main photo, or null without one and while they do not appear in People for the caller.
/// </param>
public sealed record NotificationActorResponse(Guid UserId, string DisplayName, PhotoLinksResponse? Photo);

/// <summary>What a notification is about.</summary>
/// <param name="Type">activity, community, event or opportunity.</param>
/// <param name="Id">
/// Its identifier. It equals subjectId, except for community_replied, where subjectId is the post and this its community.
/// </param>
/// <param name="Title">Its title or name.</param>
public sealed record NotificationSubjectResponse(string Type, Guid Id, string Title);
