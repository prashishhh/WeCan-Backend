using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Media;
using WeCan.Application.Features.Communities.RemoveCommunityCover;
using WeCan.Application.Features.Communities.SetCommunityCover;

namespace WeCan.Api.Features.Communities;

/// <summary>The cover of a community. Staff look at every picture before others see it (decision C7).</summary>
[ApiController]
[Route("api/v1/communities/{communityId:guid}/cover")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(StatusCodes.Status204NoContent)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class CommunityCoverController(SetCommunityCoverHandler setCommunityCoverHandler,
    RemoveCommunityCoverHandler removeCommunityCoverHandler) : ControllerBase
{
    /// <summary>Adds a cover.</summary>
    [HttpPut(Name = "SetCommunityCover")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(CoverRequest.MaxBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = CoverRequest.MaxBytes)]
    [EndpointSummary("Give a community a cover. Requires discovery:use.")]
    [EndpointDescription("Its owner and admins can; other members get 403 role_required. Send a JPEG, PNG or WebP of at most 10 MB and at least 400 pixels a side. The picture waits for staff, and the approved cover stays until then. Read the community again for newCover. Returns 400 photo_not_readable or photo_too_small, 413 photo_too_large, 404 not_found, 409 community_closed when the community is over, 429 rate_limited after 20 uploads in a day, profile photos included, and 503 photos_unavailable.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> SetCommunityCoverAsync(Guid communityId, [FromForm] CoverRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.File is null
            ? DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "photo_not_readable")
            : this.Answer(await setCommunityCoverHandler.HandleAsync(communityId, new FormPhoto(request.File),
                cancellationToken));
    }

    /// <summary>Takes the cover away.</summary>
    [HttpDelete(Name = "RemoveCommunityCover")]
    [EndpointSummary("Remove the cover of a community. Requires discovery:use.")]
    [EndpointDescription("Its owner and admins can; other members get 403 role_required. Also takes away one that waits for its check. Repeating it changes nothing. Returns 404 not_found, and 409 community_closed when the community is over.")]
    public async Task<IActionResult> RemoveCommunityCoverAsync(Guid communityId, CancellationToken cancellationToken) =>
        this.Answer(await removeCommunityCoverHandler.HandleAsync(communityId, cancellationToken));
}
