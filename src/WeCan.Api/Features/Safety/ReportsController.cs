using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Safety.ReportContent;
using WeCan.Application.Features.Safety.ReportContent;

namespace WeCan.Api.Features.Safety;

/// <summary>Reports from the app to WeCan's staff.</summary>
/// <remarks>Reports can only be sent here. Staff read them through their own sign-in, never with an app token.</remarks>
[ApiController]
[Route("api/v1/reports")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ReportsController(ReportContentHandler reportContentHandler) : ControllerBase
{
    /// <summary>Records a report.</summary>
    [HttpPost(Name = "ReportContent")]
    [Consumes("application/json")]
    [RequestSizeLimit(8 * 1024)]
    [EndpointSummary("Report a person or something they published. Requires discovery:use.")]
    [EndpointDescription("Keeps a copy of the reported text for staff. The reported person never learns who reported them. targetType: profile, with the person's user id as targetId, connection_request, with the id of a request the caller received, message, with the id of a message from the other member of a chat, photo, with the id of one photo of a profile, now_session, with the id of a WE CAN NOW session, now_invitation, with the id of an invitation the caller received, activity, with the id of an activity, community, with the id of a community that was open, community_post, with the id of a post the caller can read, community_reply, with the id of a reply the caller can read, event, with the id of an event that was published, or place, with the id of a listed place. reason: harassment, impersonation, scam, unsafe_activity, objectionable_content, under_age for a person who seems to be under 18, self_harm for somebody who may hurt themselves, child_abuse, or threat for a believable threat or somebody in danger now. Before under_age, self_harm, child_abuse and threat are sent, the app shows whom to call, because WeCan is no emergency service. A place takes incorrect_place_data, scam, unsafe_activity or objectionable_content. note: optional, up to 500 characters. Reporting the same thing again for the same reason while the first report is open returns that report; another reason joins the same case. Returns 400 invalid_target, invalid_reason or invalid_note, 404 not_found for something the caller cannot report, and 429 rate_limited with Retry-After after 10 ordinary or 30 urgent reports in 24 hours. Urgent are harassment, unsafe_activity, under_age, self_harm, child_abuse and threat.")]
    [ProducesResponseType<ReportContentResponse>(StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ReportContentAsync(ReportContentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new ReportContentCommand(request.TargetType, request.TargetId, request.Reason, request.Note);
        return await reportContentHandler.HandleAsync(command, cancellationToken) switch
        {
            ReportContentResult.Reported reported => Accepted(new ReportContentResponse(reported.ReportId)),
            ReportContentResult.InvalidTarget => Invalid("invalid_target"),
            ReportContentResult.InvalidReason => Invalid("invalid_reason"),
            ReportContentResult.InvalidNote => Invalid("invalid_note"),
            ReportContentResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            ReportContentResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
            ReportContentResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ReportContentResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected report outcome.")
        };
    }

    private ObjectResult Invalid(string code) => DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, code);
}
