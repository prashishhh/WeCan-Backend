using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Events.ListEventRegistrations;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Events.ListEventRegistrations;
using WeCan.Application.Features.Events.RegisterForEvent;
using WeCan.Application.Features.Events.RemoveEventRegistration;
using WeCan.Application.Features.Events.UnregisterFromEvent;

namespace WeCan.Api.Features.Events;

/// <summary>The people who come to an event.</summary>
/// <remarks>Only the organizer learns who they are, by display name. Everyone else sees their number.</remarks>
[ApiController]
[Route("api/v1/events/{eventId:guid}")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class EventRegistrationsController(RegisterForEventHandler registerForEventHandler,
    UnregisterFromEventHandler unregisterFromEventHandler, ListEventRegistrationsHandler listEventRegistrationsHandler,
    RemoveEventRegistrationHandler removeEventRegistrationHandler) : ControllerBase
{
    /// <summary>Takes a seat.</summary>
    [HttpPut("registration", Name = "RegisterForEvent")]
    [EndpointSummary("Register for an event. Requires discovery:use.")]
    [EndpointDescription("The caller has a seat at once, can read the onlineLink and the updates, and is reminded before the start. The organizer sees the display name. Registering again gives the same answer. Returns 409 profile_incomplete with missing until the setup is finished and staff approved a photo; 409 event_full; 409 registration_closed when it has ended or the organizer removed the caller; 409 own_event for its organizer; and 404 not_found for an event the caller may not see.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RegisterForEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        this.Answer(await registerForEventHandler.HandleAsync(eventId, cancellationToken));

    /// <summary>Gives a seat back.</summary>
    [HttpDelete("registration", Name = "UnregisterFromEvent")]
    [EndpointSummary("Give your seat back. Requires discovery:use.")]
    [EndpointDescription("No reason is needed. The seat is free at once, and the caller can register again. Giving it back again gives the same answer. Returns 409 event_closed when the event is over or cancelled, and 404 not_found for a caller who had no seat.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UnregisterFromEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        this.Answer(await unregisterFromEventHandler.HandleAsync(eventId, cancellationToken));

    /// <summary>Lists who registered.</summary>
    [HttpGet("registrations", Name = "ListEventRegistrations")]
    [EndpointSummary("List who registered for your event. Requires discovery:use.")]
    [EndpointDescription("Only the organizer may read it, with display names and nothing else of the profiles. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong value returns 400 invalid_input, and an event the caller does not organize 404 not_found.")]
    [ProducesResponseType<EventRegistrationListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListEventRegistrationsAsync(Guid eventId, [FromQuery] string? cursor,
        [FromQuery] int? limit, CancellationToken cancellationToken) =>
        this.Answer(await listEventRegistrationsHandler.HandleAsync(eventId, cursor, limit, cancellationToken),
            page => Ok(EventRegistrationListResponse.From(page)));

    /// <summary>Removes a person.</summary>
    [HttpDelete("registrations/{userId:guid}", Name = "RemoveEventRegistration")]
    [EndpointSummary("Remove a person from your event. Requires discovery:use.")]
    [EndpointDescription("The seat is free at once. The person is told without a reason and cannot register again. Removing again gives the same answer. Returns 409 event_closed when the event is over or cancelled, and 404 not_found for an event the caller does not organize or a person without a seat.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RemoveEventRegistrationAsync(Guid eventId, Guid userId,
        CancellationToken cancellationToken) =>
        this.Answer(await removeEventRegistrationHandler.HandleAsync(eventId, userId, cancellationToken));
}
