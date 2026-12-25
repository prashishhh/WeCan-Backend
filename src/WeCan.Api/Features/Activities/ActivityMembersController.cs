using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Activities.InviteToActivity;
using WeCan.Api.Features.Activities.JoinActivity;
using WeCan.Api.Features.Activities.ListActivityMembers;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Activities.AcceptActivityMember;
using WeCan.Application.Features.Activities.DeclineActivityMember;
using WeCan.Application.Features.Activities.InviteToActivity;
using WeCan.Application.Features.Activities.JoinActivity;
using WeCan.Application.Features.Activities.LeaveActivity;
using WeCan.Application.Features.Activities.ListActivityMembers;
using WeCan.Application.Features.Activities.RemoveActivityMember;

namespace WeCan.Api.Features.Activities;

/// <summary>Who takes part in an activity: joining, inviting and the host's answers.</summary>
/// <remarks>The seats of one activity are given out one after the other, so nobody gets one that is taken.</remarks>
[ApiController]
[Route("api/v1/activities")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ActivityMembersController(JoinActivityHandler joinActivityHandler,
    LeaveActivityHandler leaveActivityHandler,
    InviteToActivityHandler inviteToActivityHandler,
    ListActivityMembersHandler listActivityMembersHandler,
    AcceptActivityMemberHandler acceptActivityMemberHandler,
    DeclineActivityMemberHandler declineActivityMemberHandler,
    RemoveActivityMemberHandler removeActivityMemberHandler) : ControllerBase
{
    /// <summary>Joins an activity or asks to.</summary>
    [HttpPost("{activityId:guid}/join", Name = "JoinActivity")]
    [EndpointSummary("Join an activity, or ask its host. Requires discovery:use.")]
    [EndpointDescription("status is accepted when the caller has a seat, which also opens the group chat, or pending while the host has to answer. An invited person is accepted at once. Joining again gives the same answer. Returns 409 profile_incomplete with missing until the setup is finished and staff approved a photo; 409 activity_full; 409 already_started; 409 already_member for its host; 409 request_closed after the host refused or removed the caller, or after 3 requests; and 404 not_found for an activity the caller may not see.")]
    [ProducesResponseType<JoinActivityResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> JoinActivityAsync(Guid activityId, CancellationToken cancellationToken) =>
        this.Answer(await joinActivityHandler.HandleAsync(activityId, cancellationToken),
            status => Ok(new JoinActivityResponse(status)));

    /// <summary>Leaves an activity.</summary>
    [HttpPost("{activityId:guid}/leave", Name = "LeaveActivity")]
    [EndpointSummary("Leave an activity, take back a request or refuse an invitation. Requires discovery:use.")]
    [EndpointDescription("No reason is needed. The seat is free at once, and the group chat disappears for the caller. Leaving again gives the same answer. Returns 409 activity_closed when it is over, 409 host_cannot_leave for its host, and 404 not_found when the caller had nothing to do with it.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> LeaveActivityAsync(Guid activityId, CancellationToken cancellationToken) =>
        this.Answer(await leaveActivityHandler.HandleAsync(activityId, cancellationToken));

    /// <summary>Invites a connection.</summary>
    [HttpPost("{activityId:guid}/invitations", Name = "InviteToActivity")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Invite one of your connections to your activity. Requires discovery:use.")]
    [EndpointDescription("The person accepts with join and refuses with leave. Inviting again while they have not answered gives the same answer. Returns 409 already_invited after they refused or left, 409 already_member, 409 request_already_waiting when they asked themselves, 409 not_published for a draft, 409 already_started or activity_closed; and 404 not_found for an activity the caller does not host or a person who is no connection.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> InviteToActivityAsync(Guid activityId, InviteToActivityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await inviteToActivityHandler.HandleAsync(activityId, request.UserId, cancellationToken));
    }

    /// <summary>Lists the people of an activity.</summary>
    [HttpGet("{activityId:guid}/members", Name = "ListActivityMembers")]
    [EndpointSummary("List who takes part in an activity. Requires discovery:use.")]
    [EndpointDescription("status: accepted, or for its host also pending or invited. Only the host and accepted members may read it; everyone else sees the number in going. A person who does not appear in People has no username and photo. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong value returns 400 invalid_input.")]
    [ProducesResponseType<ActivityMemberListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListActivityMembersAsync(Guid activityId, [FromQuery] string? status,
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        this.Answer(await listActivityMembersHandler.HandleAsync(activityId, status, cursor, limit, cancellationToken),
            page => Ok(ActivityMemberListResponse.From(page)));

    /// <summary>Accepts a request.</summary>
    [HttpPost("{activityId:guid}/members/{userId:guid}/accept", Name = "AcceptActivityMember")]
    [EndpointSummary("Accept a request to join your activity. Requires discovery:use.")]
    [EndpointDescription("The person gets a seat, is told and joins the group chat. Accepting again gives the same answer. Returns 409 activity_full, 409 already_started, 409 request_closed when the person took the request back or was refused, 409 activity_closed; and 404 not_found for an activity the caller does not host or a person who did not ask.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AcceptActivityMemberAsync(Guid activityId, Guid userId,
        CancellationToken cancellationToken) =>
        this.Answer(await acceptActivityMemberHandler.HandleAsync(activityId, userId, cancellationToken));

    /// <summary>Declines a request.</summary>
    [HttpPost("{activityId:guid}/members/{userId:guid}/decline", Name = "DeclineActivityMember")]
    [EndpointSummary("Decline a request to join your activity. Requires discovery:use.")]
    [EndpointDescription("The person is told, without a reason, and cannot ask again unless the host invites them. Declining again gives the same answer. Returns 409 request_closed when the request does not wait any more, 409 activity_closed, and 404 not_found as for accepting.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeclineActivityMemberAsync(Guid activityId, Guid userId,
        CancellationToken cancellationToken) =>
        this.Answer(await declineActivityMemberHandler.HandleAsync(activityId, userId, cancellationToken));

    /// <summary>Removes a person.</summary>
    [HttpPost("{activityId:guid}/members/{userId:guid}/remove", Name = "RemoveActivityMember")]
    [EndpointSummary("Remove a member, or take back an invitation. Requires discovery:use.")]
    [EndpointDescription("The seat is free at once, the person leaves the group chat and is told without a reason. An invitation is taken back silently. Removing again gives the same answer. Returns 409 request_closed for a person who neither takes part nor is invited, 409 activity_closed when it is over, and 404 not_found as for accepting.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RemoveActivityMemberAsync(Guid activityId, Guid userId,
        CancellationToken cancellationToken) =>
        this.Answer(await removeActivityMemberHandler.HandleAsync(activityId, userId, cancellationToken));
}
