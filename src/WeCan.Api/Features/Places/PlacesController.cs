using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Places.BrowsePlaces;
using WeCan.Api.Features.Places.GetPlace;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Places.BrowsePlaces;
using WeCan.Application.Features.Places.GetPlace;
using WeCan.Application.Features.Places.ListPlaceCategories;

namespace WeCan.Api.Features.Places;

/// <summary>Places to go. They are never about a person, and nobody learns who was where.</summary>
[ApiController]
[Route("api/v1/places")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class PlacesController(BrowsePlacesHandler browsePlacesHandler, GetPlaceHandler getPlaceHandler,
    ListPlaceCategoriesHandler listPlaceCategoriesHandler) : ControllerBase
{
    /// <summary>Lists places.</summary>
    [HttpGet(Name = "BrowsePlaces")]
    [EndpointSummary("List places by name. Requires discovery:use.")]
    [EndpointDescription("category can be repeated, up to 10 codes from GET /places/categories. area takes one area code; without it, places of all of Nepal follow each other by name. q searches in English and Nepali, with 2 to 100 characters: each word of it starts a word of the name, address, category or area. limit: 1–50, 20 by default. Send nextCursor back as cursor with the same filter; it is null on the last page. Show credit beside the list. A wrong value returns 400 invalid_input. Nobody needs a finished setup to look around. Returns 404 not_found while Places is switched off.")]
    [ProducesResponseType<PlaceListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BrowsePlacesAsync([FromQuery] BrowsePlacesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return this.Answer(await browsePlacesHandler.HandleAsync(query.ToCommand(), cancellationToken),
            page => Ok(PlaceListResponse.From(page)));
    }

    /// <summary>Lists the kinds of places.</summary>
    [HttpGet("categories", Name = "ListPlaceCategories")]
    [EndpointSummary("List the kinds of places to filter by. Requires discovery:use.")]
    [EndpointDescription("The complete list, by English name, with English and Nepali names. Returns 404 not_found while Places is switched off.")]
    [ProducesResponseType<ChoiceListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListPlaceCategoriesAsync(CancellationToken cancellationToken) =>
        this.Answer(await listPlaceCategoriesHandler.HandleAsync(cancellationToken),
            items => Ok(ChoiceListResponse.From(items)));

    /// <summary>Opens one place.</summary>
    [HttpGet("{placeId:guid}", Name = "GetPlace")]
    [EndpointSummary("Read one place. Requires discovery:use.")]
    [EndpointDescription("Open directions in the phone's own map app with latitude and longitude. Show checkedAt, credit when it is there, and coverCredit with the cover when it is there. Without a cover, show the category. Returns 404 not_found for a place that is not listed any more.")]
    [ProducesResponseType<PlaceResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetPlaceAsync(Guid placeId, CancellationToken cancellationToken) =>
        this.Answer(await getPlaceHandler.HandleAsync(placeId, cancellationToken),
            details => Ok(PlaceResponse.From(details)));
}
