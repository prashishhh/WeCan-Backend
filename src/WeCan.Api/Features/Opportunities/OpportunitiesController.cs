using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Opportunities.BrowseOpportunities;
using WeCan.Api.Features.Opportunities.CreateOpportunity;
using WeCan.Api.Features.Opportunities.GetOpportunity;
using WeCan.Api.Features.Opportunities.PublishOpportunity;
using WeCan.Api.Features.Opportunities.UpdateOpportunity;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Opportunities.BrowseOpportunities;
using WeCan.Application.Features.Opportunities.CloseOpportunity;
using WeCan.Application.Features.Opportunities.CreateOpportunity;
using WeCan.Application.Features.Opportunities.GetOpportunity;
using WeCan.Application.Features.Opportunities.ListOpportunityCategories;
using WeCan.Application.Features.Opportunities.ListSkills;
using WeCan.Application.Features.Opportunities.PublishOpportunity;
using WeCan.Application.Features.Opportunities.UpdateOpportunity;

namespace WeCan.Api.Features.Opportunities;

/// <summary>Opportunities: publishing one, and finding those of others.</summary>
/// <remarks>
/// Staff check every listing before others see it. One the caller may not see looks like one that does not exist.
/// </remarks>
[ApiController]
[Route("api/v1/opportunities")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class OpportunitiesController(BrowseOpportunitiesHandler browseOpportunitiesHandler,
    ListOpportunityCategoriesHandler listOpportunityCategoriesHandler, ListSkillsHandler listSkillsHandler,
    CreateOpportunityHandler createOpportunityHandler, GetOpportunityHandler getOpportunityHandler,
    UpdateOpportunityHandler updateOpportunityHandler, PublishOpportunityHandler publishOpportunityHandler,
    CloseOpportunityHandler closeOpportunityHandler) : ControllerBase
{
    /// <summary>Lists opportunities.</summary>
    [HttpGet(Name = "BrowseOpportunities")]
    [EndpointSummary("List open opportunities, the newest first. Requires discovery:use.")]
    [EndpointDescription("category and skill can be repeated, up to 10 codes each from GET /opportunities/categories and GET /opportunities/skills; a listing that looks for one of the skills matches. workArrangement in_person or remote also finds listings that allow both; both finds only those. area takes one area code. community lists those of one community, and nothing when the caller may not see it. q searches in English and Nepali, with 2 to 100 characters: each word of it starts a word of the title, description, category or area. limit: 1–50, 20 by default. Send nextCursor back as cursor with the same filter; it is null on the last page. A wrong value returns 400 invalid_input. Nobody needs a finished setup to look around. Returns 404 not_found while Opportunities is switched off.")]
    [ProducesResponseType<OpportunityListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BrowseOpportunitiesAsync([FromQuery] BrowseOpportunitiesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return this.Answer(await browseOpportunitiesHandler.HandleAsync(query.ToCommand(), cancellationToken),
            page => Ok(OpportunityListResponse.From(page)));
    }

    /// <summary>Lists the categories.</summary>
    [HttpGet("categories", Name = "ListOpportunityCategories")]
    [EndpointSummary("List the kinds of opportunities to choose from. Requires discovery:use.")]
    [EndpointDescription("The complete list, by English name, with English and Nepali names. Returns 404 not_found while Opportunities is switched off.")]
    [ProducesResponseType<ChoiceListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListOpportunityCategoriesAsync(CancellationToken cancellationToken) =>
        this.Answer(await listOpportunityCategoriesHandler.HandleAsync(cancellationToken),
            items => Ok(ChoiceListResponse.From(items)));

    /// <summary>Lists the skills.</summary>
    [HttpGet("skills", Name = "ListSkills")]
    [EndpointSummary("List the skills that an opportunity can look for. Requires discovery:use.")]
    [EndpointDescription("The complete list, by English name, with English and Nepali names. A listing names up to 10 by code. Returns 404 not_found while Opportunities is switched off.")]
    [ProducesResponseType<ChoiceListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListSkillsAsync(CancellationToken cancellationToken) =>
        this.Answer(await listSkillsHandler.HandleAsync(cancellationToken),
            items => Ok(ChoiceListResponse.From(items)));

    /// <summary>Saves a new listing as a draft.</summary>
    [HttpPost(Name = "CreateOpportunity")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Save a new opportunity as a draft. Requires discovery:use.")]
    [EndpointDescription("Only the publisher sees a draft. clientOpportunityId is a random identifier from the app: the same one again gives the first draft back, saves nothing and does not count for the limit. Requests for money, promises of income, loans and investments are not allowed, and staff refuse them. communityId also puts it on the page of a community the caller is a member of. A wrong value returns 400 invalid_input with field; 400 contact_details_not_allowed or text_not_allowed with field; 409 profile_incomplete with missing while the setup is not finished, where a photo that waits for staff is no obstacle yet; and 429 rate_limited with Retry-After after 3 new listings in 24 hours.")]
    [ProducesResponseType<CreateOpportunityResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateOpportunityAsync(OpportunityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await createOpportunityHandler.HandleAsync(request.ToCommand(), request.ClientOpportunityId,
                cancellationToken),
            id => StatusCode(StatusCodes.Status201Created, new CreateOpportunityResponse(id)));
    }

    /// <summary>Opens one listing.</summary>
    [HttpGet("{opportunityId:guid}", Name = "GetOpportunity")]
    [EndpointSummary("Read one opportunity. Requires discovery:use.")]
    [EndpointDescription("Its publisher can always open it. Others can while it is published and open. application is what the caller sent themselves, with its introduction. waiting counts the applications without an answer, for the publisher only. Returns 404 not_found for one the caller may not see, whatever the reason.")]
    [ProducesResponseType<OpportunityResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetOpportunityAsync(Guid opportunityId, CancellationToken cancellationToken) =>
        this.Answer(await getOpportunityHandler.HandleAsync(opportunityId, cancellationToken),
            details => Ok(OpportunityResponse.From(details)));

    /// <summary>Changes a listing.</summary>
    [HttpPut("{opportunityId:guid}", Name = "UpdateOpportunity")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Change your opportunity while it is open. Requires discovery:use.")]
    [EndpointDescription("Replaces every field. Of a published one, only the deadline and the community apply at once. Everything else waits for staff: changeWaits is then true, others see the approved version until staff decide, and a later change replaces the waiting one. Sending the approved values again drops it. Applicants are told about an approved change. Returns the same 400 answers as creating, also for deadline when the 60 days without one are over; 409 waiting_for_check while staff look at it; 409 listing_closed when it is closed or expired; and 404 not_found for a listing of somebody else.")]
    [ProducesResponseType<UpdateOpportunityResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UpdateOpportunityAsync(Guid opportunityId, OpportunityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(
            await updateOpportunityHandler.HandleAsync(opportunityId, request.ToCommand(), cancellationToken),
            changed => Ok(new UpdateOpportunityResponse(changed.State, changed.ChangeWaits)));
    }

    /// <summary>Sends a draft to staff.</summary>
    [HttpPost("{opportunityId:guid}/publish", Name = "PublishOpportunity")]
    [EndpointSummary("Send your draft to staff, who publish it. Requires discovery:use.")]
    [EndpointDescription("Staff check every listing before others see it, and the publisher is told what they decide. A refused one is a draft again with refusal, and can be changed and sent again. A new one whose deadline passes while it waits is a draft again. Publishing again gives the same answer. Returns 409 profile_incomplete with missing until the setup is finished and staff approved a photo; 409 not_in_community when the publisher left the community it names or that one is not active; 409 deadline_passed; 409 listing_closed for a closed one; and 404 not_found for a listing of somebody else.")]
    [ProducesResponseType<PublishOpportunityResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> PublishOpportunityAsync(Guid opportunityId, CancellationToken cancellationToken) =>
        this.Answer(await publishOpportunityHandler.HandleAsync(opportunityId, cancellationToken),
            status => Ok(new PublishOpportunityResponse(status)));

    /// <summary>Closes a listing.</summary>
    [HttpPost("{opportunityId:guid}/close", Name = "CloseOpportunity")]
    [EndpointSummary("Close your opportunity. Requires discovery:use.")]
    [EndpointDescription("It leaves the list at once. This cannot be undone. Closing again, or closing one that has expired, gives the same answer. Returns 404 not_found for a listing of somebody else.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CloseOpportunityAsync(Guid opportunityId, CancellationToken cancellationToken) =>
        this.Answer(await closeOpportunityHandler.HandleAsync(opportunityId, cancellationToken));
}
