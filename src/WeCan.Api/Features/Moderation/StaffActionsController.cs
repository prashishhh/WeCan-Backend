using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.ListStaffActions;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.ListStaffActions;

namespace WeCan.Api.Features.Moderation;

/// <summary>The record of what staff did, for managers only. No route changes it.</summary>
[ApiController]
[Route("api/v1/staff/actions")]
[RequiresTokenServer]
[Authorize(Policy = Policies.ManageStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class StaffActionsController(ListStaffActionsHandler listStaffActionsHandler) : ControllerBase
{
    /// <summary>Lists what staff did.</summary>
    [HttpGet(Name = "ListStaffActions")]
    [EndpointSummary("Staff, manager only: who did what, when and why.")]
    [EndpointDescription("The newest first. staffId shows one member of the team only. Decisions about the manager's own WeCan account are left out. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. An unknown cursor or limit returns 400 invalid_input.")]
    [ProducesResponseType<StaffActionListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListStaffActionsAsync([FromQuery] Guid? staffId, [FromQuery] string? cursor,
        [FromQuery] int? limit, CancellationToken cancellationToken) =>
        await listStaffActionsHandler.HandleAsync(staffId, cursor, limit, cancellationToken) switch
        {
            ListStaffActionsResult.Found found => Ok(StaffActionListResponse.From(found.Page)),
            ListStaffActionsResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            ListStaffActionsResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected staff action list outcome.")
        };
}
