using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Now.BrowseNowSessions;
using WeCan.Api.Features.Now.GetOwnNow;
using WeCan.Api.Features.Now.StartNowSession;
using WeCan.Application.Features.Now.BrowseNowSessions;
using WeCan.Application.Features.Now.EndNowSession;
using WeCan.Application.Features.Now.GetOwnNow;
using WeCan.Application.Features.Now.PauseNowSession;
using WeCan.Application.Features.Now.ResumeNowSession;
using WeCan.Application.Features.Now.StartNowSession;

namespace WeCan.Api.Features.Now;

/// <summary>WE CAN NOW: telling others that the caller is free right now, and seeing who else is.</summary>
/// <remarks>
/// A session names a city or municipality and never a position, distance or place. A session that is not meant for the
/// caller looks like one that does not exist.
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
public sealed class NowSessionsController(BrowseNowSessionsHandler browseNowSessionsHandler,
    GetOwnNowHandler getOwnNowHandler, StartNowSessionHandler startNowSessionHandler,
    PauseNowSessionHandler pauseNowSessionHandler, ResumeNowSessionHandler resumeNowSessionHandler,
    EndNowSessionHandler endNowSessionHandler) : ControllerBase
{
    /// <summary>Lists who is free right now.</summary>
    [HttpGet("sessions", Name = "BrowseNowSessions")]
    [EndpointSummary("List the people who are free right now. Requires discovery:use.")]
    [EndpointDescription("Sessions of people in the caller's own city or municipality who share an intent, and of the caller's connections, the newest first. Paused, matched and finished ones are left out. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong cursor or limit returns 400 invalid_input, and an unfinished setup 409 profile_incomplete with missing; a photo that waits for staff is no obstacle. Returns 404 not_found while WE CAN NOW is switched off.")]
    [ProducesResponseType<NowSessionListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> BrowseNowSessionsAsync([FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        await browseNowSessionsHandler.HandleAsync(cursor, limit, cancellationToken) switch
        {
            BrowseNowSessionsResult.Found found => Ok(NowSessionListResponse.From(found.Page)),
            BrowseNowSessionsResult.Invalid => Coded(StatusCodes.Status400BadRequest, "invalid_input"),
            BrowseNowSessionsResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
            BrowseNowSessionsResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            BrowseNowSessionsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            BrowseNowSessionsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected session list outcome.")
        };

    /// <summary>Reads the caller's own session.</summary>
    [HttpGet("me", Name = "GetOwnNow")]
    [EndpointSummary("Read your own running session. Requires discovery:use.")]
    [EndpointDescription("session is null when none runs. lastChoices fills in the form for the next one, and is null after 30 days without a session. Returns 404 not_found while WE CAN NOW is switched off.")]
    [ProducesResponseType<OwnNowResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetOwnNowAsync(CancellationToken cancellationToken) =>
        await getOwnNowHandler.HandleAsync(cancellationToken) switch
        {
            GetOwnNowResult.Found found => Ok(OwnNowResponse.From(found.Own)),
            GetOwnNowResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            GetOwnNowResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            GetOwnNowResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected own session outcome.")
        };

    /// <summary>Starts a session.</summary>
    [HttpPost("sessions", Name = "StartNowSession")]
    [Consumes("application/json")]
    [RequestSizeLimit(4 * 1024)]
    [EndpointSummary("Tell others that you are free right now. Requires discovery:use.")]
    [EndpointDescription("Starts at once. minutes: 30, 60, 90 or 120. audience: nearby, for people in the same city or municipality who share an intent, or connections. category: a code from GET /api/v1/discovery/categories, or null. note: up to 140 characters, or null. areaCode: null for the area of the profile. A wrong value returns 400 invalid_input with field, a phone number, email address or link in the note 400 contact_details_not_allowed, and a banned word 400 text_not_allowed. Returns 409 now_already_active with the sessionId of the running session, also when another phone started it; 409 profile_incomplete with missing, where the photo has to be approved; and 409 profile_hidden while the profile is hidden. Returns 404 not_found while WE CAN NOW is switched off.")]
    [ProducesResponseType<StartNowSessionResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> StartNowSessionAsync(StartNowSessionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new StartNowSessionCommand(request.Minutes, request.Intents, request.Category, request.Note,
            request.AreaCode, request.Audience);
        return await startNowSessionHandler.HandleAsync(command, cancellationToken) switch
        {
            StartNowSessionResult.Started started => StatusCode(StatusCodes.Status201Created,
                new StartNowSessionResponse(started.SessionId, started.EndsAt)),
            StartNowSessionResult.Invalid invalid =>
                Coded(StatusCodes.Status400BadRequest, "invalid_input", ("field", invalid.Field)),
            StartNowSessionResult.ContactDetails =>
                Coded(StatusCodes.Status400BadRequest, "contact_details_not_allowed"),
            StartNowSessionResult.TextNotAllowed => Coded(StatusCodes.Status400BadRequest, "text_not_allowed"),
            StartNowSessionResult.AlreadyActive active =>
                Coded(StatusCodes.Status409Conflict, "now_already_active", ("sessionId", active.SessionId)),
            StartNowSessionResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
            StartNowSessionResult.CallerHidden => Coded(StatusCodes.Status409Conflict, "profile_hidden"),
            StartNowSessionResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            StartNowSessionResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            StartNowSessionResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected session start outcome.")
        };
    }

    /// <summary>Hides the session for now.</summary>
    [HttpPost("sessions/{sessionId:guid}/pause", Name = "PauseNowSession")]
    [EndpointSummary("Hide your session for now. Requires discovery:use.")]
    [EndpointDescription("Nobody finds it or can invite, and waiting invitations stay without being accepted. The end time does not move. Pausing again gives the same answer. Returns 409 now_ended when the session is over, 409 now_matched when an invitation is accepted, which hides it already, and 404 not_found for any other session.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> PauseNowSessionAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await pauseNowSessionHandler.HandleAsync(sessionId, cancellationToken) switch
        {
            PauseNowSessionResult.Paused => NoContent(),
            PauseNowSessionResult.Ended => Coded(StatusCodes.Status409Conflict, "now_ended"),
            PauseNowSessionResult.Matched => Coded(StatusCodes.Status409Conflict, "now_matched"),
            PauseNowSessionResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            PauseNowSessionResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            PauseNowSessionResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };

    /// <summary>Shows the session again.</summary>
    [HttpPost("sessions/{sessionId:guid}/resume", Name = "ResumeNowSession")]
    [EndpointSummary("Show your session again, after a pause or a match. Requires discovery:use.")]
    [EndpointDescription("After a match it releases the accepted invitation, so that another one can be accepted; the chat with that person stays open as agreed. The end time does not move. Repeating it gives the same answer. Returns 409 now_ended when the session is over, and 404 not_found for any other session.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ResumeNowSessionAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await resumeNowSessionHandler.HandleAsync(sessionId, cancellationToken) switch
        {
            ResumeNowSessionResult.Shown => NoContent(),
            ResumeNowSessionResult.Ended => Coded(StatusCodes.Status409Conflict, "now_ended"),
            ResumeNowSessionResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            ResumeNowSessionResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ResumeNowSessionResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };

    /// <summary>Ends the session.</summary>
    [HttpPost("sessions/{sessionId:guid}/end", Name = "EndNowSession")]
    [EndpointSummary("End your session before its time. Requires discovery:use.")]
    [EndpointDescription("It disappears at once and waiting invitations expire. A chat it opened accepts messages for 24 more hours. Ending again gives the same answer. Returns 404 not_found for any other session.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> EndNowSessionAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await endNowSessionHandler.HandleAsync(sessionId, cancellationToken) switch
        {
            EndNowSessionResult.Closed => NoContent(),
            EndNowSessionResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            EndNowSessionResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            EndNowSessionResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };

    private ObjectResult Coded(int status, string code, params (string Name, object Value)[] more) =>
        DiscoveryProblems.Coded(this, status, code, more);
}
