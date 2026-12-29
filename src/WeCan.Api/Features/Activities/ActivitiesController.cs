using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Activities.BrowseActivities;
using WeCan.Api.Features.Activities.CreateActivity;
using WeCan.Api.Features.Activities.GetActivity;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Activities.BrowseActivities;
using WeCan.Application.Features.Activities.CancelActivity;
using WeCan.Application.Features.Activities.CreateActivity;
using WeCan.Application.Features.Activities.GetActivity;
using WeCan.Application.Features.Activities.PublishActivity;
using WeCan.Application.Features.Activities.UpdateActivity;

namespace WeCan.Api.Features.Activities;

/// <summary>Activities: planning one, and finding those of others.</summary>
/// <remarks>Each answer is built for its viewer. An activity the caller may not see looks like one that does not exist.</remarks>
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
public sealed class ActivitiesController(BrowseActivitiesHandler browseActivitiesHandler,
    CreateActivityHandler createActivityHandler,
    GetActivityHandler getActivityHandler,
    UpdateActivityHandler updateActivityHandler,
    PublishActivityHandler publishActivityHandler,
    CancelActivityHandler cancelActivityHandler) : ControllerBase
{
    /// <summary>Lists activities.</summary>
    [HttpGet(Name = "BrowseActivities")]
    [EndpointSummary("List coming public activities, the soonest first. Requires discovery:use.")]
    [EndpointDescription("category can be repeated, up to 10 codes from GET /discovery/categories. area takes one area code. from and to narrow the start. community lists the activities of one community instead, with those for its members when the caller is one, and nothing when the caller may not see it. place lists the ones at one place, for its page, without those whose meeting place only members see. An activity that has started is left out; a full one stays, with going equal to capacity. q searches in English and Nepali, with 2 to 100 characters: each word of it starts a word of the title, description, category or area. limit: 1–50, 20 by default. Send nextCursor back as cursor with the same filter; it is null on the last page. A wrong value returns 400 invalid_input. Nobody needs a finished setup to look around. Returns 404 not_found while Activities is switched off.")]
    [ProducesResponseType<ActivityListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BrowseActivitiesAsync([FromQuery] BrowseActivitiesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return this.Answer(await browseActivitiesHandler.HandleAsync(query.ToCommand(), cancellationToken),
            page => Ok(ActivityListResponse.From(page)));
    }

    /// <summary>Saves a new activity as a draft.</summary>
    [HttpPost(Name = "CreateActivity")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Save a new activity as a draft. Requires discovery:use.")]
    [EndpointDescription("Only the host sees a draft. communityId puts it on the page of a community the caller is a member of, and visibility community, which needs one, shows it to the members only; an invite_only activity names none. placeId is a listed place in areaCode, and names the meeting place when meetingPlace is empty. A wrong value returns 400 invalid_input with field, where time stands for startsAt, endsAt and timeZone; 400 contact_details_not_allowed or text_not_allowed with field; 409 profile_incomplete with missing while the setup is not finished, where a photo that waits for staff is no obstacle yet; and 429 rate_limited with Retry-After after 5 new activities in 24 hours. clientActivityId is a random identifier from the app: sending the same one again returns the first draft and saves nothing, so an attempt without an answer can be repeated safely.")]
    [ProducesResponseType<CreateActivityResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateActivityAsync(ActivityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await createActivityHandler.HandleAsync(request.ToCommand(), request.ClientActivityId,
            cancellationToken),
            id => StatusCode(StatusCodes.Status201Created, new CreateActivityResponse(id)));
    }

    /// <summary>Opens one activity.</summary>
    [HttpGet("{activityId:guid}", Name = "GetActivity")]
    [EndpointSummary("Read one activity. Requires discovery:use.")]
    [EndpointDescription("A meeting place that only members see is left out for everyone else, and hasMeetingPlace says that there is one. card.canJoin says whether join would work now. waiting tells the host how many people wait for an answer. Host and members can open it for good, also when it is over or cancelled. Returns 404 not_found for one the caller may not see, whatever the reason.")]
    [ProducesResponseType<ActivityResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetActivityAsync(Guid activityId, CancellationToken cancellationToken) =>
        this.Answer(await getActivityHandler.HandleAsync(activityId, cancellationToken),
            activity => Ok(ActivityResponse.From(activity)));

    /// <summary>Changes an activity.</summary>
    [HttpPut("{activityId:guid}", Name = "UpdateActivity")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Change your activity before it starts. Requires discovery:use.")]
    [EndpointDescription("Replaces every field. Members are told when the area, the place or the time changed, and can leave. Returns the same 400 answers as creating; 409 already_started; 409 activity_closed when it is over or cancelled; 409 capacity_below_members; and 404 not_found for an activity the caller does not host.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UpdateActivityAsync(Guid activityId, ActivityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await updateActivityHandler.HandleAsync(activityId, request.ToCommand(), cancellationToken));
    }

    /// <summary>Shows a draft to others.</summary>
    [HttpPost("{activityId:guid}/publish", Name = "PublishActivity")]
    [EndpointSummary("Publish your draft. Requires discovery:use.")]
    [EndpointDescription("Others can find it from now on, and its group chat opens. Publishing again gives the same answer. Returns 409 profile_incomplete with missing until the setup is finished and staff approved a photo; 409 not_in_community when the host left the community it names or that one is not active; 409 place_not_listed when the place it names left the list; 409 already_started when the start has passed; 409 activity_closed for a cancelled one; and 404 not_found for an activity the caller does not host.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> PublishActivityAsync(Guid activityId, CancellationToken cancellationToken) =>
        this.Answer(await publishActivityHandler.HandleAsync(activityId, cancellationToken));

    /// <summary>Calls an activity off.</summary>
    [HttpPost("{activityId:guid}/cancel", Name = "CancelActivity")]
    [EndpointSummary("Cancel your activity. Requires discovery:use.")]
    [EndpointDescription("It leaves every list, every member is told, and the group chat closes 7 days later. This cannot be undone. Cancelling again gives the same answer. Returns 409 activity_closed when it is over, and 404 not_found for an activity the caller does not host.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CancelActivityAsync(Guid activityId, CancellationToken cancellationToken) =>
        this.Answer(await cancelActivityHandler.HandleAsync(activityId, cancellationToken));
}
