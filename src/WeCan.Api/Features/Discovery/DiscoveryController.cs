using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Discovery.GetDiscoveryHome;
using WeCan.Api.Features.Discovery.GetPlanAllowance;
using WeCan.Api.Features.Discovery.ListOwnItems;
using WeCan.Api.Features.Discovery.SearchDiscovery;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Discovery.GetDiscoveryHome;
using WeCan.Application.Features.Discovery.GetPlanAllowance;
using WeCan.Application.Features.Discovery.ListOwnItems;
using WeCan.Application.Features.Discovery.SearchDiscovery;

namespace WeCan.Api.Features.Discovery;

/// <summary>The screens that bring all of Discovery together: the first one, the search, and My Discovery.</summary>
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
    SearchDiscoveryHandler searchDiscoveryHandler, ListOwnItemsHandler listOwnItemsHandler,
    GetPlanAllowanceHandler getPlanAllowanceHandler) : ControllerBase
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

    /// <summary>Searches everything but people.</summary>
    [HttpGet("search", Name = "SearchDiscovery")]
    [EndpointSummary("Search activities, events, communities, places and opportunities. Requires discovery:use.")]
    [EndpointDescription("q: what to look for, in English or Nepali, with 2 to 100 characters. Each word of it has to start a word of the title or name, the description, the category or the area. area takes one area code; without it, all of Nepal is searched. Returns up to 6 cards of each list, the first ones that list gives for the same q. A list is null while its feature is switched off and empty when nothing fits. People are never found. A wrong value returns 400 invalid_input.")]
    [ProducesResponseType<DiscoverySearchResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> SearchDiscoveryAsync([FromQuery] string? q, [FromQuery] string? area,
        CancellationToken cancellationToken) =>
        this.Answer(await searchDiscoveryHandler.HandleAsync(q, area, cancellationToken),
            cards => Ok(DiscoverySearchResponse.From(cards)));

    /// <summary>Lists what the caller takes part in.</summary>
    [HttpGet("mine", Name = "ListOwnItems")]
    [EndpointSummary("List your own plans, groups, listings and applications. Requires discovery:use.")]
    [EndpointDescription("type: activity, event, community, opportunity or application. when: current, the default, or past. Current also holds your drafts, requests that wait and invitations; an application is past once it was answered or withdrawn. waiting counts the people who wait for your answer. needsAnswer: true lists only invitations to you and the items with waiting above 0. An activity has host, and an event has organizer and its approved cover, the same as on their cards; host and organizer are null for every other type. Both have going and capacity, and an activity the conversationId of its group chat for its host and members. A community has its approved cover, members and newPosts, the same as on its card. An opportunity has its category. An application has the publisher of its listing, and the conversationId of their chat once it is accepted; both are null after a block. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. Returns 404 not_found while the feature is switched off.")]
    [ProducesResponseType<OwnItemListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ListOwnItemsAsync([FromQuery] string? type, [FromQuery] string? when,
        [FromQuery] bool needsAnswer, [FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        this.Answer(await listOwnItemsHandler.HandleAsync(
            new ListOwnItemsCommand(type, when, needsAnswer, cursor, limit), cancellationToken),
            page => Ok(OwnItemListResponse.From(page)));

    /// <summary>Reads what the caller can still plan.</summary>
    [HttpGet("plan-allowance", Name = "GetPlanAllowance")]
    [EndpointSummary("Read how many new activities, events and opportunities you can still make. Requires discovery:use.")]
    [EndpointDescription("Read it before showing the form. left counts down with every new draft and up again 24 hours after each one; nextAt says when the next one is possible while left is 0. needsCheck is true when staff look at the next event before others see it, so it should not start within the next 24 hours. activities, events or opportunities is null while that feature is switched off, and 404 not_found while all three are.")]
    [ProducesResponseType<PlanAllowanceResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetPlanAllowanceAsync(CancellationToken cancellationToken) =>
        this.Answer(await getPlanAllowanceHandler.HandleAsync(cancellationToken),
            own => Ok(PlanAllowanceResponse.From(own)));
}
