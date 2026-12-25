using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.DismissReportCase;
using WeCan.Api.Features.Moderation.GetReportCase;
using WeCan.Api.Features.Moderation.RemoveReportedContent;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.DismissReportCase;
using WeCan.Application.Features.Moderation.GetReportCase;
using WeCan.Application.Features.Moderation.RemoveReportedContent;

namespace WeCan.Api.Features.Moderation;

/// <summary>Reports from people in the app, and what staff decide about them.</summary>
[ApiController]
[Route("api/v1/staff/reports")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class ReportCasesController(GetReportCaseHandler getReportCaseHandler,
    DismissReportCaseHandler dismissReportCaseHandler, RemoveReportedContentHandler removeReportedContentHandler)
    : ControllerBase
{
    /// <summary>Opens a report case.</summary>
    [HttpGet("{caseId:guid}", Name = "GetReportCase")]
    [EndpointSummary("Staff: open the reports about one record.")]
    [EndpointDescription("Each report holds a copy of the text as it was when it was reported, so a later edit hides nothing. Opening a case is recorded. When evidenceRestricted is true, only a manager sees notes, copies and photos. A decided case stays readable; its notes and copies are removed after 12 months. Returns 404 not_found also for a case that only somebody else on the team may handle.")]
    [ProducesResponseType<ReportCaseResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetReportCaseAsync(Guid caseId, CancellationToken cancellationToken) =>
        await getReportCaseHandler.HandleAsync(caseId, cancellationToken) switch
        {
            GetReportCaseResult.Found found => Ok(ReportCaseResponse.From(found.Case, found.Photos)),
            GetReportCaseResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetReportCaseResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected report case outcome.")
        };

    /// <summary>Closes a case because nothing broke a rule.</summary>
    [HttpPost("{caseId:guid}/dismissal", Name = "DismissReportCase")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: close a report case without an action.")]
    [EndpointDescription("Closes every report of the case and tells the reporters that their report was reviewed, without the outcome. The reported person is not told. Returns 409 case_changed when more reports arrived than reportCount: open the case again. Returns 400 invalid_input with the field, and 404 not_found for a case that is closed or that only somebody else may handle.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DismissReportCaseAsync(Guid caseId, DismissReportCaseRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await dismissReportCaseHandler.HandleAsync(caseId, request.ReportCount,
            request.Reason, cancellationToken));
    }

    /// <summary>Removes what a case is about.</summary>
    [HttpPost("{caseId:guid}/content-removal", Name = "RemoveReportedContent")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: remove the reported content and close the case.")]
    [EndpointDescription("A profile loses its bio and is hidden until the person writes a new one. A connection request loses its introduction. A message shows as deleted. A photo is taken away. A WE CAN NOW session or invitation loses its note. The person gets a notification with the broken rule, never who reported it. To warn, suspend or ban as well, do it afterwards with the same caseId. Returns 400 invalid_input with the field, and 404 not_found for a case that is closed or that only somebody else may handle.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RemoveReportedContentAsync(Guid caseId, RemoveReportedContentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await removeReportedContentHandler.HandleAsync(caseId, request.Rule,
            request.Reason, cancellationToken));
    }
}
