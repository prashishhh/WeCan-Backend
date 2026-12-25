using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.AddPlace;
using WeCan.Api.Features.Moderation.CheckPlace;
using WeCan.Api.Features.Moderation.CorrectPlace;
using WeCan.Api.Features.Moderation.GetStaffPlace;
using WeCan.Api.Features.Moderation.HidePlace;
using WeCan.Api.Features.Moderation.ListStaffPlaces;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.AddPlace;
using WeCan.Application.Features.Moderation.CheckPlace;
using WeCan.Application.Features.Moderation.CorrectPlace;
using WeCan.Application.Features.Moderation.GetStaffPlace;
using WeCan.Application.Features.Moderation.HidePlace;
using WeCan.Application.Features.Moderation.ListPlace;
using WeCan.Application.Features.Moderation.ListStaffPlaces;

namespace WeCan.Api.Features.Moderation;

/// <summary>The work of the team on places: filling gaps and correcting entries (decision C19).</summary>
[ApiController]
[Route("api/v1/staff/places")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class StaffPlacesController(ListStaffPlacesHandler listStaffPlacesHandler,
    GetStaffPlaceHandler getStaffPlaceHandler, AddPlaceHandler addPlaceHandler,
    CorrectPlaceHandler correctPlaceHandler, ListPlaceHandler listPlaceHandler, HidePlaceHandler hidePlaceHandler,
    CheckPlaceHandler checkPlaceHandler) : ControllerBase
{
    /// <summary>Finds places.</summary>
    [HttpGet(Name = "ListStaffPlaces")]
    [EndpointSummary("Staff: find places, also those that people do not see.")]
    [EndpointDescription("By name. name finds a part of it, status is draft, listed, needs_checking or hidden, and area takes one area code. limit: 1–50, 20 by default. Send nextCursor back as cursor with the same filter. Returns 400 invalid_input for a wrong value.")]
    [ProducesResponseType<StaffPlaceListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListStaffPlacesAsync([FromQuery] ListStaffPlacesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await listStaffPlacesHandler.HandleAsync(query.ToCommand(), cancellationToken) switch
        {
            ListStaffPlacesResult.Found found => Ok(StaffPlaceListResponse.From(found.Page)),
            ListStaffPlacesResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            ListStaffPlacesResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected outcome.")
        };
    }

    /// <summary>Opens a place.</summary>
    [HttpGet("{placeId:guid}", Name = "GetStaffPlace")]
    [EndpointSummary("Staff: open a place with its corrections and open reports.")]
    [EndpointDescription("corrections shows each corrected field beside what OpenStreetMap says, and isNew marks one where that changed since. missingSince is there when OpenStreetMap lost the entry. Returns 404 not_found when there is no such place.")]
    [ProducesResponseType<StaffPlaceResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetStaffPlaceAsync(Guid placeId, CancellationToken cancellationToken) =>
        await getStaffPlaceHandler.HandleAsync(placeId, cancellationToken) switch
        {
            GetStaffPlaceResult.Found found => Ok(StaffPlaceResponse.From(found.Place)),
            GetStaffPlaceResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetStaffPlaceResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected outcome.")
        };

    /// <summary>Adds a place.</summary>
    [HttpPost(Name = "AddPlace")]
    [Consumes("application/json")]
    [RequestSizeLimit(8 * 1024)]
    [EndpointSummary("Staff: add a place that OpenStreetMap does not have.")]
    [EndpointDescription("Only what the team checked itself, never copied from another map or website. listed false saves a draft that only the team sees. The city or municipality follows from the position. Returns 400 invalid_input with field, where position stands for one outside Nepal.")]
    [ProducesResponseType<AddPlaceResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> AddPlaceAsync(AddPlaceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await addPlaceHandler.HandleAsync(request.Content.ToInput(), request.Listed, cancellationToken) switch
        {
            AddPlaceResult.Added added =>
                StatusCode(StatusCodes.Status201Created, new AddPlaceResponse(added.PlaceId)),
            AddPlaceResult.Refused refused => DecisionProblems.Answer(this, refused.Reason),
            _ => throw new InvalidOperationException("Unexpected outcome.")
        };
    }

    /// <summary>Corrects a place.</summary>
    [HttpPut("{placeId:guid}", Name = "CorrectPlace")]
    [Consumes("application/json")]
    [RequestSizeLimit(8 * 1024)]
    [EndpointSummary("Staff: change what a place says, and answer its reports.")]
    [EndpointDescription("Send every value. For an entry of OpenStreetMap, only what differs from it is kept as a correction, which stays when OpenStreetMap is read again; sending its own values takes the correction back. The people who reported the place learn that it was reviewed. Returns 400 invalid_input with field, 404 not_found, and 409 case_changed when more reports arrived than reportCount.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CorrectPlaceAsync(Guid placeId, CorrectPlaceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await correctPlaceHandler.HandleAsync(placeId, request.Content.ToInput(),
            request.ReportCount, cancellationToken));
    }

    /// <summary>Lists a place.</summary>
    [HttpPost("{placeId:guid}/list", Name = "ListPlace")]
    [EndpointSummary("Staff: show a place to everybody.")]
    [EndpointDescription("For a draft, a hidden place, or one that OpenStreetMap lost and that still exists. Listing a listed place changes nothing. Returns 404 not_found.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ListPlaceAsync(Guid placeId, CancellationToken cancellationToken) =>
        DecisionProblems.Answer(this, await listPlaceHandler.HandleAsync(placeId, cancellationToken));

    /// <summary>Hides a place.</summary>
    [HttpPost("{placeId:guid}/hide", Name = "HidePlace")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: take a place off the list, and answer its reports.")]
    [EndpointDescription("For one that closed for good or is no public place. It stays hidden when OpenStreetMap is read again. Returns 400 invalid_input without a reason, 404 not_found, and 409 case_changed when more reports arrived than reportCount.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> HidePlaceAsync(Guid placeId, HidePlaceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await hidePlaceHandler.HandleAsync(placeId, request.ReportCount,
            request.Reason, cancellationToken));
    }

    /// <summary>Leaves a place as it is.</summary>
    [HttpPost("{placeId:guid}/check", Name = "CheckPlace")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: note that a place is right as it is, and answer its reports.")]
    [EndpointDescription("Keeps a correction where OpenStreetMap says something new. Returns 400 invalid_input, 404 not_found, 409 case_changed when more reports arrived than reportCount, and 409 place_needs_decision for one that OpenStreetMap lost: list or hide it.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CheckPlaceAsync(Guid placeId, CheckPlaceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this,
            await checkPlaceHandler.HandleAsync(placeId, request.ReportCount, cancellationToken));
    }
}
