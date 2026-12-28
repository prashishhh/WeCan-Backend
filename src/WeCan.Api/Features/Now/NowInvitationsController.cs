using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Now.AcceptNowInvitation;
using WeCan.Api.Features.Now.ListNowInvitations;
using WeCan.Api.Features.Now.SendNowInvitation;
using WeCan.Application.Features.Now.AcceptNowInvitation;
using WeCan.Application.Features.Now.CancelNowInvitation;
using WeCan.Application.Features.Now.DeclineNowInvitation;
using WeCan.Application.Features.Now.GetNowInvitation;
using WeCan.Application.Features.Now.ListNowInvitations;
using WeCan.Application.Features.Now.SendNowInvitation;

namespace WeCan.Api.Features.Now;

/// <summary>Inviting the publisher of a session, and answering or taking back an invitation.</summary>
/// <remarks>
/// No answer tells that a person hid or blocked the caller, or that a session is for connections only. Each of these
/// looks like a session that does not exist.
/// </remarks>
[ApiController]
[Route("api/v1/now")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class NowInvitationsController(ListNowInvitationsHandler listNowInvitationsHandler,
    GetNowInvitationHandler getNowInvitationHandler, SendNowInvitationHandler sendNowInvitationHandler,
    AcceptNowInvitationHandler acceptNowInvitationHandler, DeclineNowInvitationHandler declineNowInvitationHandler,
    CancelNowInvitationHandler cancelNowInvitationHandler) : ControllerBase
{
    /// <summary>Lists invitations.</summary>
    [HttpGet("invitations", Name = "ListNowInvitations")]
    [EndpointSummary("List the invitations of sessions that still run. Requires discovery:use.")]
    [EndpointDescription("direction: received, or sent. The newest first, with status pending or accepted. details is what the session says, and contact what is between the other person and the caller. An invitation that was declined, cancelled or released, or whose session is over, is not listed. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong direction, cursor or limit returns 400 invalid_input. Returns 404 not_found while WE CAN NOW is switched off.")]
    [ProducesResponseType<NowInvitationListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListNowInvitationsAsync([FromQuery] string? direction,
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        await listNowInvitationsHandler.HandleAsync(direction, cursor, limit, cancellationToken) switch
        {
            ListNowInvitationsResult.Found found => Ok(NowInvitationListResponse.From(found.Page)),
            ListNowInvitationsResult.Invalid => Coded(StatusCodes.Status400BadRequest, "invalid_input"),
            ListNowInvitationsResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            ListNowInvitationsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListNowInvitationsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected invitation list outcome.")
        };

    /// <summary>Opens one invitation.</summary>
    [HttpGet("invitations/{invitationId:guid}", Name = "GetNowInvitation")]
    [EndpointSummary("Read one invitation you received or sent. Requires discovery:use.")]
    [EndpointDescription("The same as in the list, for the subjectId of a notification. Returns 404 not_found, whatever the reason, for an invitation that was declined, cancelled or released, whose session is over, or that is between other people. Returns 404 not_found while WE CAN NOW is switched off.")]
    [ProducesResponseType<NowInvitationResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetNowInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        await getNowInvitationHandler.HandleAsync(invitationId, cancellationToken) switch
        {
            GetNowInvitationResult.Found found => Ok(NowInvitationResponse.From(found.Invitation)),
            GetNowInvitationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            GetNowInvitationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            GetNowInvitationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };

    /// <summary>Invites the publisher of a session.</summary>
    [HttpPost("sessions/{sessionId:guid}/invitations", Name = "SendNowInvitation")]
    [Consumes("application/json")]
    [RequestSizeLimit(4 * 1024)]
    [EndpointSummary("Ask somebody who is free right now to meet. Requires discovery:use.")]
    [EndpointDescription("One invitation for each session, and no chat opens before it is accepted. note: up to 140 characters, or null. Returns 400 invalid_note or text_not_allowed; 404 not_found for a session that is not meant for the caller, whatever the reason; 409 now_ended when it is over, 409 already_invited, 409 now_unavailable while its publisher hides it, 409 profile_incomplete with missing, or 409 profile_hidden while the caller's own profile is hidden; and 429 rate_limited with Retry-After after 20 invitations in 24 hours.")]
    [ProducesResponseType<SendNowInvitationResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SendNowInvitationAsync(Guid sessionId, SendNowInvitationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await sendNowInvitationHandler.HandleAsync(sessionId, request.Note, cancellationToken) switch
        {
            SendNowInvitationResult.Sent sent =>
                StatusCode(StatusCodes.Status201Created, new SendNowInvitationResponse(sent.InvitationId)),
            SendNowInvitationResult.InvalidNote => Coded(StatusCodes.Status400BadRequest, "invalid_note"),
            SendNowInvitationResult.TextNotAllowed => Coded(StatusCodes.Status400BadRequest, "text_not_allowed"),
            SendNowInvitationResult.SessionEnded => Coded(StatusCodes.Status409Conflict, "now_ended"),
            SendNowInvitationResult.AlreadyInvited => Coded(StatusCodes.Status409Conflict, "already_invited"),
            SendNowInvitationResult.SessionHidden => Coded(StatusCodes.Status409Conflict, "now_unavailable"),
            SendNowInvitationResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
            SendNowInvitationResult.CallerHidden => Coded(StatusCodes.Status409Conflict, "profile_hidden"),
            SendNowInvitationResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
            SendNowInvitationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            SendNowInvitationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            SendNowInvitationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }

    /// <summary>Accepts a received invitation.</summary>
    [HttpPost("invitations/{invitationId:guid}/accept", Name = "AcceptNowInvitation")]
    [EndpointSummary("Accept an invitation to your session. Requires discovery:use.")]
    [EndpointDescription("Hides the session, opens a chat of the two people and tells the sender. It does not connect them, and the chat accepts messages until 24 hours after the session ends, unless they connect. Accepting again gives the same answer. Returns 409 now_ended when the session is over, 409 now_paused while it is paused, 409 now_matched while another invitation is accepted, 409 invitation_closed when it was declined or cancelled, and 404 not_found for any other invitation.")]
    [ProducesResponseType<AcceptNowInvitationResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AcceptNowInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        await acceptNowInvitationHandler.HandleAsync(invitationId, cancellationToken) switch
        {
            AcceptNowInvitationResult.Accepted accepted =>
                Ok(new AcceptNowInvitationResponse(accepted.ConversationId)),
            AcceptNowInvitationResult.SessionPaused => Coded(StatusCodes.Status409Conflict, "now_paused"),
            AcceptNowInvitationResult.SessionMatched => Coded(StatusCodes.Status409Conflict, "now_matched"),
            AcceptNowInvitationResult.Closed => Coded(StatusCodes.Status409Conflict, "invitation_closed"),
            AcceptNowInvitationResult.SessionEnded => Coded(StatusCodes.Status409Conflict, "now_ended"),
            AcceptNowInvitationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            AcceptNowInvitationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            AcceptNowInvitationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };

    /// <summary>Declines a received invitation.</summary>
    [HttpPost("invitations/{invitationId:guid}/decline", Name = "DeclineNowInvitation")]
    [EndpointSummary("Decline an invitation to your session. Requires discovery:use.")]
    [EndpointDescription("The sender is not told. Declining again gives the same answer. Returns 409 now_ended when the session is over, 409 invitation_closed when the invitation was accepted or cancelled, and 404 not_found for any other invitation.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeclineNowInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        await declineNowInvitationHandler.HandleAsync(invitationId, cancellationToken) switch
        {
            DeclineNowInvitationResult.Declined => NoContent(),
            DeclineNowInvitationResult.Closed => Coded(StatusCodes.Status409Conflict, "invitation_closed"),
            DeclineNowInvitationResult.SessionEnded => Coded(StatusCodes.Status409Conflict, "now_ended"),
            DeclineNowInvitationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            DeclineNowInvitationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            DeclineNowInvitationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };

    /// <summary>Takes back a sent invitation.</summary>
    [HttpPost("invitations/{invitationId:guid}/cancel", Name = "CancelNowInvitation")]
    [EndpointSummary("Take back an invitation you sent. Requires discovery:use.")]
    [EndpointDescription("Before the answer, the invitation and its notification disappear for the publisher. After it was accepted, this ends the plan: the publisher is told with now_plan_cancelled, their session becomes paused, and the chat stays open as agreed. It still counts as the one invitation for that session. Cancelling again gives the same answer. Returns 409 now_ended when the session is over, 409 invitation_closed when the invitation was declined or released, and 404 not_found for any other invitation.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CancelNowInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        await cancelNowInvitationHandler.HandleAsync(invitationId, cancellationToken) switch
        {
            CancelNowInvitationResult.Cancelled => NoContent(),
            CancelNowInvitationResult.Closed => Coded(StatusCodes.Status409Conflict, "invitation_closed"),
            CancelNowInvitationResult.SessionEnded => Coded(StatusCodes.Status409Conflict, "now_ended"),
            CancelNowInvitationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            CancelNowInvitationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            CancelNowInvitationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };

    private ObjectResult Coded(int status, string code) => DiscoveryProblems.Coded(this, status, code);
}
