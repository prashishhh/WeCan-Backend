using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Communities.BrowseCommunities;
using WeCan.Api.Features.Communities.CreateCommunity;
using WeCan.Api.Features.Communities.GetCommunity;
using WeCan.Api.Features.Communities.UpdateCommunity;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Communities.BrowseCommunities;
using WeCan.Application.Features.Communities.CloseCommunity;
using WeCan.Application.Features.Communities.CreateCommunity;
using WeCan.Application.Features.Communities.GetCommunity;
using WeCan.Application.Features.Communities.SubmitCommunity;
using WeCan.Application.Features.Communities.UpdateCommunity;

namespace WeCan.Api.Features.Communities;

/// <summary>Communities: founding one, and finding those of others.</summary>
/// <remarks>Each answer is built for its viewer. A community the caller may not see looks like one that does not exist.</remarks>
[ApiController]
[Route("api/v1/communities")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class CommunitiesController(
    BrowseCommunitiesHandler browseCommunitiesHandler,
    CreateCommunityHandler createCommunityHandler,
    GetCommunityHandler getCommunityHandler,
    UpdateCommunityHandler updateCommunityHandler,
    SubmitCommunityHandler submitCommunityHandler,
    CloseCommunityHandler closeCommunityHandler) : ControllerBase
{
    /// <summary>Lists communities.</summary>
    [HttpGet(Name = "BrowseCommunities")]
    [EndpointSummary("List active communities that can be found, the newest first. Requires discovery:use.")]
    [EndpointDescription("category can be repeated, up to 10 codes from GET /discovery/categories. area takes one area code, and scope local, regional or global. A private community is listed, an invite-only one never. q searches in English and Nepali, with 2 to 100 characters: each word of it starts a word of the name, description, category or area. limit: 1–50, 20 by default. Send nextCursor back as cursor with the same filter; it is null on the last page. A wrong value returns 400 invalid_input. Returns 404 not_found while Communities is switched off.")]
    [ProducesResponseType<CommunityListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BrowseCommunitiesAsync([FromQuery] BrowseCommunitiesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return this.Answer(await browseCommunitiesHandler.HandleAsync(query.ToCommand(), cancellationToken),
            page => Ok(CommunityListResponse.From(page)));
    }

    /// <summary>Saves a new community as a draft.</summary>
    [HttpPost(Name = "CreateCommunity")]
    [Consumes("application/json")]
    [RequestSizeLimit(32 * 1024)]
    [EndpointSummary("Save a new community as a draft. Requires discovery:use.")]
    [EndpointDescription("Only its owner sees a draft. A wrong value returns 400 invalid_input with field, also when areaCode does not fit scope; 400 contact_details_not_allowed or text_not_allowed with field; 409 profile_incomplete with missing while the setup is not finished, where a photo that waits for staff is no obstacle yet; and 429 rate_limited with Retry-After after a new community within 24 hours.")]
    [ProducesResponseType<CreateCommunityResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateCommunityAsync(CommunityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await createCommunityHandler.HandleAsync(request.ToCommand(), cancellationToken),
            id => StatusCode(StatusCodes.Status201Created, new CreateCommunityResponse(id)));
    }

    /// <summary>Opens one community.</summary>
    [HttpGet("{communityId:guid}", Name = "GetCommunity")]
    [EndpointSummary("Read one community. Requires discovery:use.")]
    [EndpointDescription("Its owner and members can open it also after it closed. Everyone else sees one that is listed, or that they asked to join or were invited to. waitingRequests is there for the owner and admins, and refusal for the owner of a draft that staff gave back. closesAt is set while it has no owner. Returns 404 not_found for a community the caller may not see.")]
    [ProducesResponseType<CommunityResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetCommunityAsync(Guid communityId, CancellationToken cancellationToken) =>
        this.Answer(await getCommunityHandler.HandleAsync(communityId, cancellationToken),
            community => Ok(CommunityResponse.From(community)));

    /// <summary>Changes a community.</summary>
    [HttpPut("{communityId:guid}", Name = "UpdateCommunity")]
    [Consumes("application/json")]
    [RequestSizeLimit(32 * 1024)]
    [EndpointSummary("Change a draft, or an active community as its owner or admin. Requires discovery:use.")]
    [EndpointDescription("Send every field again. Of an active community, the joining rule and a visibility for fewer people apply at once. A new name, description, rules, category, scope or area and a visibility for more people wait for staff: changeWaits is then true, others see the approved version until staff decide, and a later change replaces the waiting one. Sending the approved values again drops it. Members are told about an approved change. Returns the same 400 problems as creating one; 409 waiting_for_check while staff look at it; 409 read_only or community_closed; 403 role_required for a caller who sees the community and is neither its owner nor an admin; and 404 not_found otherwise.")]
    [ProducesResponseType<UpdateCommunityResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UpdateCommunityAsync(Guid communityId, CommunityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await updateCommunityHandler.HandleAsync(communityId, request.ToCommand(),
            cancellationToken), changed => Ok(new UpdateCommunityResponse(changed.State, changed.ChangeWaits)));
    }

    /// <summary>Sends a draft to staff.</summary>
    [HttpPost("{communityId:guid}/publish", Name = "SubmitCommunity")]
    [EndpointSummary("Publish your draft, which staff open after a check. Requires discovery:use.")]
    [EndpointDescription("Staff look at every new community, usually within 24 hours. It opens when they approve it, and comes back as a draft with refusal when they do not. The owner gets a notification either way. Sending it again gives the same answer. Returns 409 profile_incomplete with missing until the setup is finished and staff approved a photo; 409 read_only or community_closed; 403 role_required for a caller who sees the community and does not own it, and 404 not_found otherwise.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SubmitCommunityAsync(Guid communityId, CancellationToken cancellationToken) =>
        this.Answer(await submitCommunityHandler.HandleAsync(communityId, cancellationToken));

    /// <summary>Closes a community.</summary>
    [HttpPost("{communityId:guid}/close", Name = "CloseCommunity")]
    [EndpointSummary("Close your community for good. Requires discovery:use.")]
    [EndpointDescription("It leaves every list, and nobody joins or writes any more. Its members can still read it. Waiting requests and invitations end. This cannot be undone. Closing again gives the same answer. Returns 403 role_required for a caller who sees the community and does not own it, and 404 not_found otherwise.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CloseCommunityAsync(Guid communityId, CancellationToken cancellationToken) =>
        this.Answer(await closeCommunityHandler.HandleAsync(communityId, cancellationToken));
}
