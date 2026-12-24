using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Discovery.GetDiscoveryHome;
using WeCan.Api.Features.Discovery.ListOwnItems;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Discovery.GetDiscoveryHome;
using WeCan.Application.Features.Discovery.ListOwnItems;

namespace WeCan.Api.Features.Discovery;

/// <summary>The screens that bring all of Discovery together: the first one, and My Discovery.</summary>
[ApiController]
[Route("api/v1/discovery")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class DiscoveryController(GetDiscoveryHomeHandler getDiscoveryHomeHandler,
    ListOwnItemsHandler listOwnItemsHandler) : ControllerBase
{
    /// <summary>Reads the first screen.</summary>
    [HttpGet("home", Name = "GetDiscoveryHome")]
    [EndpointSummary("Read the first screen of Discovery. Requires discovery:use.")]
    [EndpointDescription("Up to 6 cards of each list, the same ones that list starts with. area: the code of another city or municipality to look at; the saved one by default, and all of Nepal while none is saved. A list is null while its feature is switched off and empty when nothing fits. Works before the profile is filled in: missing then names what it needs, and people is null.")]
    [ProducesResponseType<DiscoveryHomeResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetDiscoveryHomeAsync([FromQuery] string? area,
        CancellationToken cancellationToken) =>
        this.Answer(await getDiscoveryHomeHandler.HandleAsync(area, cancellationToken),
            home => Ok(DiscoveryHomeResponse.From(home)));

    /// <summary>Lists what the caller takes part in.</summary>
    [HttpGet("mine", Name = "ListOwnItems")]
    [EndpointSummary("List your own plans, groups, listings and applications. Requires discovery:use.")]
    [EndpointDescription("type: activity, event, community, opportunity or application. when: current, the default, or past. Current also holds your drafts, requests that wait and invitations; an application is past once it was answered or withdrawn. waiting counts the people who wait for your answer. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. Returns 404 not_found while the feature is switched off.")]
    [ProducesResponseType<OwnItemListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ListOwnItemsAsync([FromQuery] string? type, [FromQuery] string? when,
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        this.Answer(await listOwnItemsHandler.HandleAsync(new ListOwnItemsCommand(type, when, cursor, limit),
            cancellationToken), page => Ok(OwnItemListResponse.From(page)));
}
