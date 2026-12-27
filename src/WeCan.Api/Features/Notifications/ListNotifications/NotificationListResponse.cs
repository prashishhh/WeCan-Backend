using WeCan.Application.Features.Notifications.ListNotifications;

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
        [.. found.Page.Items.Select(item => new NotificationResponse(item.Id, item.Code,
            item.Actor is { } actor ? new NotificationActorResponse(actor.UserId, actor.DisplayName) : null,
            item.SubjectId, item.At, item.IsRead))],
        found.Unread, found.Page.Next?.Encode());
}

/// <summary>One notification. It never holds the text of a message or request.</summary>
/// <param name="NotificationId">Its identifier.</param>
/// <param name="Type">What happened: connection_requested, connection_accepted, connection_matched, message_received, report_reviewed, warning_received, content_removed, photo_approved, photo_refused, now_invitation_received, now_invitation_accepted, now_ending, activity_requested, activity_accepted, activity_declined, activity_changed, activity_cancelled, activity_reminder, activity_invited, community_approved, community_refused, community_requested, community_accepted, community_invited, community_role_changed or community_replied. The app ignores a type it does not know.</param>
/// <param name="Actor">Who caused it, or null when nobody did.</param>
/// <param name="SubjectId">The request, connection, conversation, report or account notice it is about.</param>
/// <param name="CreatedAt">When it happened, in UTC.</param>
/// <param name="Read">Whether the caller has read it.</param>
public sealed record NotificationResponse(Guid NotificationId, string Type, NotificationActorResponse? Actor,
    Guid SubjectId, DateTimeOffset CreatedAt, bool Read);

/// <summary>The person who caused a notification.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="DisplayName">Their display name.</param>
public sealed record NotificationActorResponse(Guid UserId, string DisplayName);
