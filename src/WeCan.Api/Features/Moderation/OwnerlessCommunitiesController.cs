using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.GetOwnerlessCommunity;
using WeCan.Api.Features.Moderation.NameCommunityOwner;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.GetOwnerlessCommunity;
using WeCan.Application.Features.Moderation.NameCommunityOwner;

namespace WeCan.Api.Features.Moderation;

/// <summary>Communities whose owner is gone and that need a new one.</summary>
[ApiController]
[Route("api/v1/staff/communities/{communityId:guid}")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class OwnerlessCommunitiesController(
    GetOwnerlessCommunityHandler getOwnerlessCommunityHandler,
    NameCommunityOwnerHandler nameCommunityOwnerHandler) : ControllerBase
{
    /// <summary>Opens a community without an owner.</summary>
    [HttpGet(Name = "GetOwnerlessCommunity")]
    [EndpointSummary("Staff: open a read-only community that needs an owner.")]
    [EndpointDescription("It closes at closesAt unless somebody is named. Returns 404 not_found for a community that has an owner or is closed, and for one that only somebody else on the team may handle.")]
    [ProducesResponseType<OwnerlessCommunityResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetOwnerlessCommunityAsync(Guid communityId,
        CancellationToken cancellationToken) =>
        await getOwnerlessCommunityHandler.HandleAsync(communityId, cancellationToken) switch
        {
            GetOwnerlessCommunityResult.Found found => Ok(OwnerlessCommunityResponse.From(found.Item)),
            GetOwnerlessCommunityResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetOwnerlessCommunityResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected outcome.")
        };

    /// <summary>Names an owner.</summary>
    [HttpPost("owner", Name = "NameCommunityOwner")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: make a member the owner of a read-only community.")]
    [EndpointDescription("The community is active again, and the person gets a notification. Ask them first: this gives them its requests and its rules to look after. Returns 400 invalid_input without a reason; 403 conflict_of_interest for the caller or a connection of theirs; and 404 not_found when the community has an owner or the person is no member with an active account.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> NameCommunityOwnerAsync(Guid communityId, NameCommunityOwnerRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await nameCommunityOwnerHandler.HandleAsync(communityId,
            request.UserId, request.Reason, cancellationToken));
    }
}
