using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.DecideAppeal;
using WeCan.Api.Features.Moderation.GetAppeal;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.DecideAppeal;
using WeCan.Application.Features.Moderation.GetAppeal;

namespace WeCan.Api.Features.Moderation;

/// <summary>Appeals of suspended and banned people.</summary>
[ApiController]
[Route("api/v1/staff/appeals/{appealId:guid}")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class AppealsController(GetAppealHandler getAppealHandler, DecideAppealHandler decideAppealHandler)
    : ControllerBase
{
    /// <summary>Opens an appeal.</summary>
    [HttpGet(Name = "GetAppeal")]
    [EndpointSummary("Staff: open an appeal against a suspension or ban.")]
    [EndpointDescription("Shows what the person wrote, the restriction, and who set it and why. Opening it is recorded. Returns 404 not_found once it is decided or the restriction ended, and for a person that only somebody else on the team may handle.")]
    [ProducesResponseType<AppealResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetAppealAsync(Guid appealId, CancellationToken cancellationToken) =>
        await getAppealHandler.HandleAsync(appealId, cancellationToken) switch
        {
            GetAppealResult.Found found => Ok(AppealResponse.From(found.Appeal)),
            GetAppealResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetAppealResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected appeal outcome.")
        };

    /// <summary>Answers an appeal.</summary>
    [HttpPost("decision", Name = "DecideAppeal")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: accept or refuse an appeal. Manager only: an appeal against a ban.")]
    [EndpointDescription("accept true ends the suspension or ban at once. The person gets an email, and sees a refusal on the account page. A ban needs a manager and an authenticator code from the last 10 minutes (403 forbidden or confirmation_required). Returns 409 other_person_needed when the caller set the restriction and somebody else on the team may decide, 400 invalid_input with the field, 404 not_found for an appeal that does not wait any more, and 403 conflict_of_interest.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DecideAppealAsync(Guid appealId, DecideAppealRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await decideAppealHandler.HandleAsync(appealId, request.Accept,
            request.Reason, cancellationToken));
    }
}
