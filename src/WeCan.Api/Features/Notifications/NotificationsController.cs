using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Notifications.ListNotifications;
using WeCan.Api.Features.Notifications.MarkNotificationsRead;
using WeCan.Application.Features.Notifications.ListNotifications;
using WeCan.Application.Features.Notifications.MarkNotificationRead;
using WeCan.Application.Features.Notifications.MarkNotificationsRead;

namespace WeCan.Api.Features.Notifications;

/// <summary>The caller's own notifications inside the app.</summary>
[ApiController]
[Route("api/v1/notifications")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class NotificationsController(ListNotificationsHandler listNotificationsHandler,
    MarkNotificationReadHandler markNotificationReadHandler,
    MarkNotificationsReadHandler markNotificationsReadHandler) : ControllerBase
{
    /// <summary>Lists the notifications.</summary>
    [HttpGet(Name = "ListNotifications")]
    [EndpointSummary("List your notifications. Requires discovery:use.")]
    [EndpointDescription("The newest first, for 90 days. Each names a record to open and never holds what somebody wrote in a message, request or post. actor.photo is null without an approved photo and while the person does not appear in People for the caller. subject names the activity, community, event or opportunity it is about; it is null, without a reason, when the caller may not see that now, and for every other type. changes names what changed in the plan of activity_changed and event_changed: time, place, link or details; a newer one also names what an unread earlier one did. type: connection_requested, connection_accepted, connection_matched, message_received, report_reviewed, warning_received, content_removed, photo_approved, photo_refused, now_invitation_received, now_invitation_accepted, now_ending, now_plan_cancelled, activity_requested, activity_accepted, activity_declined, activity_changed, activity_cancelled, activity_reminder, activity_invited, community_approved, community_refused, community_requested, community_accepted, community_invited, community_role_changed or community_replied; later features add more, so ignore an unknown one. unreadCount covers the whole list and stops at 100. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. An unknown cursor or limit returns 400 invalid_input.")]
    [ProducesResponseType<NotificationListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListNotificationsAsync([FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        await listNotificationsHandler.HandleAsync(cursor, limit, cancellationToken) switch
        {
            ListNotificationsResult.Found found => Ok(NotificationListResponse.From(found)),
            ListNotificationsResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            ListNotificationsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListNotificationsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected notification list outcome.")
        };

    /// <summary>Marks a notification as read.</summary>
    [HttpPut("{notificationId:guid}/read", Name = "MarkNotificationRead")]
    [EndpointSummary("Mark a notification as read. Requires discovery:use.")]
    [EndpointDescription("Marking it again changes nothing. Returns 404 not_found for a notification that is not the caller's.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> MarkNotificationReadAsync(Guid notificationId,
        CancellationToken cancellationToken) =>
        await markNotificationReadHandler.HandleAsync(notificationId, cancellationToken) switch
        {
            MarkNotificationReadResult.Marked => NoContent(),
            MarkNotificationReadResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            MarkNotificationReadResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            MarkNotificationReadResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected read outcome.")
        };

    /// <summary>Marks the notifications up to a time as read.</summary>
    [HttpPut("read", Name = "MarkNotificationsRead")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Mark all your notifications up to a time as read. Requires discovery:use.")]
    [EndpointDescription("until is the createdAt of the newest notification the app has shown, exactly as it was sent. Notifications made after it stay unread, so one that arrives meanwhile is not missed. Repeating it changes nothing. A missing or wrong until returns 400.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> MarkNotificationsReadAsync(MarkNotificationsReadRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await markNotificationsReadHandler.HandleAsync(request.Until, cancellationToken));
    }
}
