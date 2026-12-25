using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.GetContentCheck;
using WeCan.Api.Features.Moderation.RefuseContent;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.ApproveContent;
using WeCan.Application.Features.Moderation.GetContentCheck;
using WeCan.Application.Features.Moderation.RefuseContent;

namespace WeCan.Api.Features.Moderation;

/// <summary>The check of communities, and later of events and listings, before others see them.</summary>
[ApiController]
[Route("api/v1/staff/checks/{checkId:guid}")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ContentChecksController(
    GetContentCheckHandler getContentCheckHandler,
    ApproveContentHandler approveContentHandler,
    RefuseContentHandler refuseContentHandler) : ControllerBase
{
    /// <summary>Opens content to check.</summary>
    [HttpGet(Name = "GetContentCheck")]
    [EndpointSummary("Staff: open a community that waits for its check.")]
    [EndpointDescription("Shows exactly what the owner sent, which they cannot change while it waits. Returns 404 not_found when nothing waits under this identifier, and for content that only somebody else on the team may check.")]
    [ProducesResponseType<ContentCheckResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetContentCheckAsync(Guid checkId, CancellationToken cancellationToken) =>
        await getContentCheckHandler.HandleAsync(checkId, cancellationToken) switch
        {
            GetContentCheckResult.Found found => Ok(ContentCheckResponse.From(found.Item)),
            GetContentCheckResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetContentCheckResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected outcome.")
        };

    /// <summary>Opens content to others.</summary>
    [HttpPost("approval", Name = "ApproveContent")]
    [EndpointSummary("Staff: approve waiting content.")]
    [EndpointDescription("Others can find it at once, and its owner gets a notification. Returns 404 not_found for content that does not wait any more.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ApproveContentAsync(Guid checkId, CancellationToken cancellationToken) =>
        DecisionProblems.Answer(this, await approveContentHandler.HandleAsync(checkId, cancellationToken));

    /// <summary>Gives content back.</summary>
    [HttpPost("refusal", Name = "RefuseContent")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: refuse waiting content.")]
    [EndpointDescription("It becomes a draft again. The owner gets a notification and reads message beside the draft, and can send it again after a change. Returns 400 invalid_input without a message, and 404 not_found for content that does not wait any more.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RefuseContentAsync(Guid checkId, RefuseContentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this,
            await refuseContentHandler.HandleAsync(checkId, request.Message, cancellationToken));
    }
}
