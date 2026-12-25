using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Profiles.SearchAreas;
using WeCan.Application.Features.Profiles.ListActivityCategories;
using WeCan.Application.Features.Profiles.ListInterests;
using WeCan.Application.Features.Profiles.ListLanguages;
using WeCan.Application.Features.Profiles.SearchAreas;

namespace WeCan.Api.Features.Profiles;

/// <summary>
/// The lists that people choose from in Discovery: interests, languages, categories and the areas of Nepal.
/// </summary>
/// <remarks>
/// The lists hold no personal data. They still need <c>discovery:use</c> and an account that may use Discovery, so no
/// part of Discovery opens for anyone else. An area is chosen by name; the app never sends a position.
/// </remarks>
[ApiController]
[Route("api/v1/discovery")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class DiscoveryChoicesController(ListInterestsHandler listInterestsHandler,
    ListLanguagesHandler listLanguagesHandler, ListActivityCategoriesHandler listActivityCategoriesHandler,
    SearchAreasHandler searchAreasHandler) : ControllerBase
{
    /// <summary>Lists the interests.</summary>
    [HttpGet("interests", Name = "ListInterests")]
    [EndpointSummary("List the interests to choose from. Requires discovery:use.")]
    [EndpointDescription("The complete list, by English name, with English and Nepali names. A profile names up to 10 by code.")]
    [ProducesResponseType<ChoiceListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListInterestsAsync(CancellationToken cancellationToken) =>
        await listInterestsHandler.HandleAsync(cancellationToken) switch
        {
            ListInterestsResult.Found found => Ok(ChoiceListResponse.From(found.Items)),
            ListInterestsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListInterestsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected interests outcome.")
        };

    /// <summary>Lists the languages.</summary>
    [HttpGet("languages", Name = "ListLanguages")]
    [EndpointSummary("List the languages to choose from. Requires discovery:use.")]
    [EndpointDescription("The complete list, by English name, with English and Nepali names. A profile names up to 5 by code.")]
    [ProducesResponseType<ChoiceListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListLanguagesAsync(CancellationToken cancellationToken) =>
        await listLanguagesHandler.HandleAsync(cancellationToken) switch
        {
            ListLanguagesResult.Found found => Ok(ChoiceListResponse.From(found.Items)),
            ListLanguagesResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListLanguagesResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected languages outcome.")
        };

    /// <summary>Lists the categories.</summary>
    [HttpGet("categories", Name = "ListActivityCategories")]
    [EndpointSummary("List what people do together, to choose a category from. Requires discovery:use.")]
    [EndpointDescription("The complete list with English and Nepali names, by English name and with other last. WE CAN NOW takes one of its codes.")]
    [ProducesResponseType<ChoiceListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListActivityCategoriesAsync(CancellationToken cancellationToken) =>
        await listActivityCategoriesHandler.HandleAsync(cancellationToken) switch
        {
            ListActivityCategoriesResult.Found found => Ok(ChoiceListResponse.From(found.Items)),
            ListActivityCategoriesResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListActivityCategoriesResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected categories outcome.")
        };

    /// <summary>Finds cities and municipalities by name.</summary>
    [HttpGet("areas", Name = "SearchAreas")]
    [EndpointSummary("Find a city or municipality of Nepal by name. Requires discovery:use.")]
    [EndpointDescription("Matches the English or Nepali name, or the start of the district name, for all 753 cities and municipalities. query: 2–50 characters with at least two letters, or 400 invalid_input. Returns at most 20, names that start with the text first and larger cities before smaller ones. Several areas share a name, so show the district. Wait for a short pause in typing before each search.")]
    [ProducesResponseType<AreaListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SearchAreasAsync([FromQuery] string? query, CancellationToken cancellationToken) =>
        await searchAreasHandler.HandleAsync(query, cancellationToken) switch
        {
            SearchAreasResult.Found found => Ok(new AreaListResponse([.. found.Items.Select(AreaResponse.From)])),
            SearchAreasResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            SearchAreasResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            SearchAreasResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected area search outcome.")
        };
}
