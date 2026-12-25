using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Events.ListEventUpdates;
using WeCan.Api.Features.Events.SendEventUpdate;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Events.ListEventUpdates;
using WeCan.Application.Features.Events.SendEventUpdate;

namespace WeCan.Api.Features.Events;

/// <summary>What an organizer tells everyone registered.</summary>
/// <remarks>Only the organizer and registered people read it. Nobody can answer here.</remarks>
[ApiController]
[Route("api/v1/events/{eventId:guid}/updates")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class EventUpdatesController(ListEventUpdatesHandler listEventUpdatesHandler,
    SendEventUpdateHandler sendEventUpdateHandler) : ControllerBase
{
    /// <summary>Lists the updates.</summary>
    [HttpGet(Name = "ListEventUpdates")]
    [EndpointSummary("List what the organizer told registered people. Requires discovery:use.")]
    [EndpointDescription("The newest first. The organizer and registered people can read them for good, also when the event is over or cancelled. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong value returns 400 invalid_input, and an event the caller does not take part in 404 not_found.")]
    [ProducesResponseType<EventUpdateListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListEventUpdatesAsync(Guid eventId, [FromQuery] string? cursor,
        [FromQuery] int? limit, CancellationToken cancellationToken) =>
        this.Answer(await listEventUpdatesHandler.HandleAsync(eventId, cursor, limit, cancellationToken),
            page => Ok(EventUpdateListResponse.From(page)));

    /// <summary>Tells everyone registered something.</summary>
    [HttpPost(Name = "SendEventUpdate")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Send an update to everyone registered for your event. Requires discovery:use.")]
    [EndpointDescription("Each person is told once; a newer update replaces an unread notification. Sending the same clientUpdateId again returns the first answer and tells nobody twice. A wrong value returns 400 invalid_input, and a banned word 400 text_not_allowed. Returns 409 not_published before the event was public; 409 event_closed from 7 days after its end or cancellation; 429 rate_limited with Retry-After after 5 updates in 24 hours; and 404 not_found for an event the caller does not organize.")]
    [ProducesResponseType<SendEventUpdateResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SendEventUpdateAsync(Guid eventId, SendEventUpdateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await sendEventUpdateHandler.HandleAsync(eventId, request.ClientUpdateId, request.Text,
            cancellationToken), id => StatusCode(StatusCodes.Status201Created, new SendEventUpdateResponse(id)));
    }
}
