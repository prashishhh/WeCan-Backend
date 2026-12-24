using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.GetAccountNotice;
using WeCan.Application.Features.Moderation.GetAccountNotice;

namespace WeCan.Api.Features.Moderation;

/// <summary>What staff decided about the caller, inside the app.</summary>
[ApiController]
[Route("api/v1/account/notices")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class AccountNoticesController(GetAccountNoticeHandler getAccountNoticeHandler) : ControllerBase
{
    /// <summary>Opens a warning or the news that something was removed.</summary>
    [HttpGet("{noticeId:guid}", Name = "GetAccountNotice")]
    [EndpointSummary("Open a warning, or what our team removed. Requires discovery:use.")]
    [EndpointDescription("The subject of a warning_received or content_removed notification. It names the broken rule and what was removed, never who reported it. Returns 404 not_found for a notice that is not the caller's.")]
    [ProducesResponseType<AccountNoticeResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetAccountNoticeAsync(Guid noticeId, CancellationToken cancellationToken) =>
        await getAccountNoticeHandler.HandleAsync(noticeId, cancellationToken) switch
        {
            GetAccountNoticeResult.Found { Notice: var notice } => Ok(new AccountNoticeResponse(notice.Id,
                notice.KindCode, notice.RuleCode, notice.RemovedCode, notice.At)),
            GetAccountNoticeResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetAccountNoticeResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            GetAccountNoticeResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected notice outcome.")
        };
}
