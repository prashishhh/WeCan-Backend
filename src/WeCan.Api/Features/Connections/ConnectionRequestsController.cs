using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Connections.AcceptConnectionRequest;
using WeCan.Api.Features.Connections.ListConnectionRequests;
using WeCan.Api.Features.Connections.SendConnectionRequest;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Connections.AcceptConnectionRequest;
using WeCan.Application.Features.Connections.CancelConnectionRequest;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Connections.DeclineConnectionRequest;
using WeCan.Application.Features.Connections.ListConnectionRequests;
using WeCan.Application.Features.Connections.SendConnectionRequest;

namespace WeCan.Api.Features.Connections;

/// <summary>Asking someone to connect, and answering or taking back a request.</summary>
/// <remarks>
/// No answer tells that a person hid, blocked the caller or declined for good. Each of these looks like a person who
/// does not exist.
/// </remarks>
[ApiController]
[Route("api/v1/connections/requests")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ConnectionRequestsController(ListConnectionRequestsHandler listConnectionRequestsHandler,
    SendConnectionRequestHandler sendConnectionRequestHandler,
    AcceptConnectionRequestHandler acceptConnectionRequestHandler,
    DeclineConnectionRequestHandler declineConnectionRequestHandler,
    CancelConnectionRequestHandler cancelConnectionRequestHandler) : ControllerBase
{
    /// <summary>Lists waiting requests.</summary>
    [HttpGet(Name = "ListConnectionRequests")]
    [EndpointSummary("List the connection requests that wait for an answer. Requires discovery:use.")]
    [EndpointDescription("direction: received, or sent. The newest first. An answered, cancelled or expired request is not listed. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong direction, cursor or limit returns 400 invalid_input.")]
    [ProducesResponseType<ConnectionRequestListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListConnectionRequestsAsync([FromQuery] string? direction,
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        await listConnectionRequestsHandler.HandleAsync(direction, cursor, limit, cancellationToken) switch
        {
            ListConnectionRequestsResult.Found found => Ok(ConnectionRequestListResponse.From(found.Page)),
            ListConnectionRequestsResult.Invalid => Coded(StatusCodes.Status400BadRequest, "invalid_input"),
            ListConnectionRequestsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListConnectionRequestsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected request list outcome.")
        };

    /// <summary>Asks a person to connect.</summary>
    [HttpPost(Name = "SendConnectionRequest")]
    [Consumes("application/json")]
    [RequestSizeLimit(4 * 1024)]
    [EndpointSummary("Ask a person to connect. Requires discovery:use.")]
    [EndpointDescription("The request waits 14 days, and no chat opens before it is accepted. Returns 400 invalid_introduction, contact_details_not_allowed for a phone number, email address or link in the introduction, text_not_allowed, or invalid_input for the caller's own account; 404 not_found for a person who cannot be asked, whatever the reason; 409 profile_hidden when the caller does not appear in People, 409 request_already_waiting with requestId and direction (sent or received), 409 already_connected with connectionId, or 409 request_too_soon within 30 days of a decline; and 429 rate_limited with Retry-After after 20 requests in 24 hours, or 3 to the same person.")]
    [ProducesResponseType<SendConnectionRequestResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SendConnectionRequestAsync(SendConnectionRequestRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await sendConnectionRequestHandler.HandleAsync(request.UserId, request.Introduction,
            cancellationToken) switch
        {
            SendConnectionRequestResult.Sent sent => StatusCode(StatusCodes.Status201Created,
                new SendConnectionRequestResponse(sent.RequestId, sent.ExpiresAt)),
            SendConnectionRequestResult.InvalidIntroduction =>
                Coded(StatusCodes.Status400BadRequest, "invalid_introduction"),
            SendConnectionRequestResult.ContactDetails =>
                Coded(StatusCodes.Status400BadRequest, "contact_details_not_allowed"),
            SendConnectionRequestResult.TextNotAllowed => Coded(StatusCodes.Status400BadRequest, "text_not_allowed"),
            SendConnectionRequestResult.Oneself => Coded(StatusCodes.Status400BadRequest, "invalid_input"),
            SendConnectionRequestResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            SendConnectionRequestResult.CallerHidden => Coded(StatusCodes.Status409Conflict, "profile_hidden"),
            SendConnectionRequestResult.AlreadyWaiting waiting => Coded(StatusCodes.Status409Conflict,
                "request_already_waiting", ("requestId", waiting.RequestId),
                ("direction", waiting.Direction is RequestDirection.Sent ? "sent" : "received")),
            SendConnectionRequestResult.AlreadyConnected connected => Coded(StatusCodes.Status409Conflict,
                "already_connected", ("connectionId", connected.ConnectionId)),
            SendConnectionRequestResult.TooSoon => Coded(StatusCodes.Status409Conflict, "request_too_soon"),
            SendConnectionRequestResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
            SendConnectionRequestResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            SendConnectionRequestResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };
    }

    /// <summary>Accepts a received request.</summary>
    [HttpPost("{requestId:guid}/accept", Name = "AcceptConnectionRequest")]
    [EndpointSummary("Accept a connection request you received. Requires discovery:use.")]
    [EndpointDescription("Connects the two people, opens their chat and tells the sender. Accepting again gives the same answer. Returns 409 request_closed when the request was declined, cancelled or expired, and 404 not_found for any other request.")]
    [ProducesResponseType<AcceptConnectionRequestResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AcceptConnectionRequestAsync(Guid requestId,
        CancellationToken cancellationToken) =>
        await acceptConnectionRequestHandler.HandleAsync(requestId, cancellationToken) switch
        {
            // The connection keeps the identifier of its request.
            AcceptConnectionRequestResult.Accepted accepted =>
                Ok(new AcceptConnectionRequestResponse(requestId, accepted.ConversationId)),
            AcceptConnectionRequestResult.Closed => Coded(StatusCodes.Status409Conflict, "request_closed"),
            AcceptConnectionRequestResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            AcceptConnectionRequestResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            AcceptConnectionRequestResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };

    /// <summary>Declines a received request.</summary>
    [HttpPost("{requestId:guid}/decline", Name = "DeclineConnectionRequest")]
    [EndpointSummary("Decline a connection request you received. Requires discovery:use.")]
    [EndpointDescription("The sender is not told. They can ask once more after 30 days, and never again after a second decline. Declining again gives the same answer. Returns 409 request_closed when the request was accepted, cancelled or expired, and 404 not_found for any other request.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeclineConnectionRequestAsync(Guid requestId,
        CancellationToken cancellationToken) =>
        await declineConnectionRequestHandler.HandleAsync(requestId, cancellationToken) switch
        {
            DeclineConnectionRequestResult.Declined => NoContent(),
            DeclineConnectionRequestResult.Closed => Coded(StatusCodes.Status409Conflict, "request_closed"),
            DeclineConnectionRequestResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            DeclineConnectionRequestResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            DeclineConnectionRequestResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };

    /// <summary>Takes back a sent request.</summary>
    [HttpPost("{requestId:guid}/cancel", Name = "CancelConnectionRequest")]
    [EndpointSummary("Take back a connection request you sent. Requires discovery:use.")]
    [EndpointDescription("The request and its notification disappear for the other person. Cancelling again gives the same answer. Returns 409 request_closed when the request was answered or expired, and 404 not_found for any other request.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CancelConnectionRequestAsync(Guid requestId,
        CancellationToken cancellationToken) =>
        await cancelConnectionRequestHandler.HandleAsync(requestId, cancellationToken) switch
        {
            CancelConnectionRequestResult.Cancelled => NoContent(),
            CancelConnectionRequestResult.Closed => Coded(StatusCodes.Status409Conflict, "request_closed"),
            CancelConnectionRequestResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            CancelConnectionRequestResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            CancelConnectionRequestResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };

    private ObjectResult Coded(int status, string code, params (string Name, object Value)[] more) =>
        DiscoveryProblems.Coded(this, status, code, more);
}
