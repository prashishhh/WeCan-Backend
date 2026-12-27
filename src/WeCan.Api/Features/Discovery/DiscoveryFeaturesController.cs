using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Discovery.ListDiscoveryFeatures;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Discovery.ListDiscoveryFeatures;

namespace WeCan.Api.Features.Discovery;

/// <summary>Which Discovery features the app may show.</summary>
[ApiController]
[Route("api/v1/discovery/features")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class DiscoveryFeaturesController(ListDiscoveryFeaturesHandler listDiscoveryFeaturesHandler)
    : ControllerBase
{
    /// <summary>Lists the open features.</summary>
    [HttpGet(Name = "ListDiscoveryFeatures")]
    [EndpointSummary("List the Discovery features that are open. Requires discovery:use.")]
    [EndpointDescription("Any of people, now, activities, communities, events, places, opportunities and swiping. Show only these: the routes of any other feature answer 404. The answer can change at any time, so read it when Discovery opens.")]
    [ProducesResponseType<DiscoveryFeatureListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListDiscoveryFeaturesAsync(CancellationToken cancellationToken) =>
        await listDiscoveryFeaturesHandler.HandleAsync(cancellationToken) switch
        {
            ListDiscoveryFeaturesResult.Found found => Ok(new DiscoveryFeatureListResponse(found.Features)),
            ListDiscoveryFeaturesResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListDiscoveryFeaturesResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected feature list outcome.")
        };
}
