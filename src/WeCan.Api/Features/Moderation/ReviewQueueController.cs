using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.ListReviewQueue;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.ListReviewQueue;

namespace WeCan.Api.Features.Moderation;

/// <summary>What waits for staff.</summary>
[ApiController]
[Route("api/v1/staff/queue")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ReviewQueueController(ListReviewQueueHandler listReviewQueueHandler) : ControllerBase
{
    /// <summary>Lists what waits for staff.</summary>
    [HttpGet(Name = "ListReviewQueue")]
    [EndpointSummary("Staff: what waits for a check or a decision.")]
    [EndpointDescription("The first 50 items: critical ones first, then urgent ones, then the longest waiting. All open reports about one record are one item. Items about the caller, or for staff also about a connection of theirs or a member of the team, are left out and only counted in forOthers.")]
    [ProducesResponseType<ReviewQueueResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListReviewQueueAsync(CancellationToken cancellationToken) =>
        await listReviewQueueHandler.HandleAsync(cancellationToken) is { } work
            ? Ok(ReviewQueueResponse.From(work)) : Forbid(StaffAuthentication.SchemeName);
}
