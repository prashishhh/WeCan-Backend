using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Events.BrowseEvents;
using WeCan.Api.Features.Events.CreateEvent;
using WeCan.Api.Features.Events.GetEvent;
using WeCan.Api.Features.Events.PublishEvent;
using WeCan.Api.Features.Events.UpdateEvent;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Events.BrowseEvents;
using WeCan.Application.Features.Events.CancelEvent;
using WeCan.Application.Features.Events.CreateEvent;
using WeCan.Application.Features.Events.GetEvent;
using WeCan.Application.Features.Events.PublishEvent;
using WeCan.Application.Features.Events.UpdateEvent;

namespace WeCan.Api.Features.Events;

/// <summary>Events: planning one, and finding those of others.</summary>
/// <remarks>Each answer is built for its viewer. An event the caller may not see looks like one that does not exist.</remarks>
[ApiController]
[Route("api/v1/events")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class EventsController(BrowseEventsHandler browseEventsHandler, CreateEventHandler createEventHandler,
    GetEventHandler getEventHandler, UpdateEventHandler updateEventHandler, PublishEventHandler publishEventHandler,
    CancelEventHandler cancelEventHandler) : ControllerBase
{
    /// <summary>Lists events.</summary>
    [HttpGet(Name = "BrowseEvents")]
    [EndpointSummary("List coming public events, the soonest first. Requires discovery:use.")]
    [EndpointDescription("category can be repeated, up to 10 codes from GET /discovery/categories. area takes one area code. from and to narrow the start. community lists the events of one community instead, with those for its members when the caller is one, and nothing when the caller may not see it. place lists the ones at one place, for its page. An event that has started is left out; a full one stays, with registered equal to capacity. q searches in English and Nepali, with 2 to 100 characters: each word of it starts a word of the title, description, venue, category or area. limit: 1–50, 20 by default. Send nextCursor back as cursor with the same filter; it is null on the last page. A wrong value returns 400 invalid_input. Nobody needs a finished setup to look around. Returns 404 not_found while Events is switched off.")]
    [ProducesResponseType<EventListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BrowseEventsAsync([FromQuery] BrowseEventsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return this.Answer(await browseEventsHandler.HandleAsync(query.ToCommand(), cancellationToken),
            page => Ok(EventListResponse.From(page)));
    }

    /// <summary>Saves a new event as a draft.</summary>
    [HttpPost(Name = "CreateEvent")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Save a new event as a draft. Requires discovery:use.")]
    [EndpointDescription("Only the organizer sees a draft. It needs a venue, an onlineLink or both. communityId puts it on the page of a community the caller is a member of, and visibility community, which needs one, shows it to the members only. placeId is a listed place in areaCode, and names the venue when venue is empty. A wrong value returns 400 invalid_input with field, where time stands for startsAt, endsAt and timeZone; 400 contact_details_not_allowed or text_not_allowed with field; 409 profile_incomplete with missing while the setup is not finished, where a photo that waits for staff is no obstacle yet; and 429 rate_limited with Retry-After after 3 new events in 24 hours. clientEventId is a random identifier from the app: sending the same one again returns the first draft and saves nothing, so an attempt without an answer can be repeated safely.")]
    [ProducesResponseType<CreateEventResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateEventAsync(EventRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await createEventHandler.HandleAsync(request.ToCommand(), request.ClientEventId,
            cancellationToken),
            id => StatusCode(StatusCodes.Status201Created, new CreateEventResponse(id)));
    }

    /// <summary>Opens one event.</summary>
    [HttpGet("{eventId:guid}", Name = "GetEvent")]
    [EndpointSummary("Read one event. Requires discovery:use.")]
    [EndpointDescription("onlineLink is null for everyone but the organizer and registered people, and isOnline says that there is one. card.canRegister says whether registering would work now. Both can open the event for good, also when it is over or cancelled. Returns 404 not_found for one the caller may not see, whatever the reason.")]
    [ProducesResponseType<EventResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        this.Answer(await getEventHandler.HandleAsync(eventId, cancellationToken),
            details => Ok(EventResponse.From(details)));

    /// <summary>Changes an event.</summary>
    [HttpPut("{eventId:guid}", Name = "UpdateEvent")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Change your event before it starts. Requires discovery:use.")]
    [EndpointDescription("Replaces every field. For a published event, the time, the seats and another way of writing the same venue (capitals, spaces and punctuation) apply at once. A new title, description, category or link, any other change of the venue and another area wait for staff: changeWaits is then true, others see the approved version until staff decide, and a later change replaces the waiting one. Sending the approved values again drops it. Registered people are told about a new time, venue or link and about every approved change, and can give their seat back. Returns the same 400 answers as creating; 409 waiting_for_check while staff look at it; 409 already_started; 409 event_closed when it is over or cancelled; 409 capacity_below_registered; and 404 not_found for an event the caller does not organize.")]
    [ProducesResponseType<UpdateEventResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UpdateEventAsync(Guid eventId, EventRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await updateEventHandler.HandleAsync(eventId, request.ToCommand(), cancellationToken),
            changed => Ok(new UpdateEventResponse(changed.State, changed.ChangeWaits)));
    }

    /// <summary>Shows a draft to others.</summary>
    [HttpPost("{eventId:guid}/publish", Name = "PublishEvent")]
    [EndpointSummary("Publish your draft. Requires discovery:use.")]
    [EndpointDescription("status is published when others can find the event from now on, or waiting_for_check when staff look at it first: the first event of an organizer, and the next one after staff removed one. The organizer is told what staff decide. An event whose start passes while it waits becomes a draft again. Publishing again gives the same answer. Returns 409 profile_incomplete with missing until the setup is finished and staff approved a photo; 409 not_in_community when the organizer left the community it names or that one is not active; 409 place_not_listed when the place it names left the list; 409 already_started when the start has passed; 409 event_closed for a cancelled one; and 404 not_found for an event the caller does not organize.")]
    [ProducesResponseType<PublishEventResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> PublishEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        this.Answer(await publishEventHandler.HandleAsync(eventId, cancellationToken),
            status => Ok(new PublishEventResponse(status)));

    /// <summary>Calls an event off.</summary>
    [HttpPost("{eventId:guid}/cancel", Name = "CancelEvent")]
    [EndpointSummary("Cancel your event. Requires discovery:use.")]
    [EndpointDescription("It leaves every list and everyone registered is told. The organizer can send updates for 7 more days. This cannot be undone. Cancelling again gives the same answer. Returns 409 event_closed when it is over, and 404 not_found for an event the caller does not organize.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CancelEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        this.Answer(await cancelEventHandler.HandleAsync(eventId, cancellationToken));
}
