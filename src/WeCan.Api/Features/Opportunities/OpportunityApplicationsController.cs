using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Opportunities.AcceptApplication;
using WeCan.Api.Features.Opportunities.ApplyToOpportunity;
using WeCan.Api.Features.Opportunities.ListOpportunityApplications;
using WeCan.Application.Features.Opportunities.AcceptApplication;
using WeCan.Application.Features.Opportunities.ApplyToOpportunity;
using WeCan.Application.Features.Opportunities.DeclineApplication;
using WeCan.Application.Features.Opportunities.ListOpportunityApplications;
using WeCan.Application.Features.Opportunities.WithdrawApplication;

namespace WeCan.Api.Features.Opportunities;

/// <summary>Applying to a listing, and answering or taking back an application.</summary>
/// <remarks>Only the publisher learns who applied and how many did.</remarks>
[ApiController]
[Route("api/v1/opportunities/{opportunityId:guid}/applications")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class OpportunityApplicationsController(
    ListOpportunityApplicationsHandler listOpportunityApplicationsHandler,
    ApplyToOpportunityHandler applyToOpportunityHandler, AcceptApplicationHandler acceptApplicationHandler,
    DeclineApplicationHandler declineApplicationHandler,
    WithdrawApplicationHandler withdrawApplicationHandler) : ControllerBase
{
    /// <summary>Lists the applications to a listing.</summary>
    [HttpGet(Name = "ListOpportunityApplications")]
    [EndpointSummary("List who applied to your opportunity. Requires discovery:use.")]
    [EndpointDescription("For the publisher only, also after the listing closed. status: pending (the default), accepted or declined. The newest first. person.username and person.photo are null while the person does not appear in People. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong value returns 400 invalid_input. Returns 404 not_found for a listing of somebody else, so nobody else learns that anyone applied.")]
    [ProducesResponseType<OpportunityApplicationListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListOpportunityApplicationsAsync(Guid opportunityId, [FromQuery] string? status,
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        this.Answer(await listOpportunityApplicationsHandler.HandleAsync(opportunityId, status, cursor, limit,
            cancellationToken), page => Ok(OpportunityApplicationListResponse.From(page)));

    /// <summary>Applies to a listing.</summary>
    [HttpPost(Name = "ApplyToOpportunity")]
    [Consumes("application/json")]
    [RequestSizeLimit(4 * 1024)]
    [EndpointSummary("Apply to an opportunity with a short introduction. Requires discovery:use.")]
    [EndpointDescription("No chat opens before the publisher accepts. One application for each listing: applying again returns the first one unchanged while it waits or once it is accepted. introduction: up to 200 characters. Returns 400 invalid_input or text_not_allowed with field; 409 profile_incomplete with missing, or 409 profile_hidden while the caller's own profile is hidden; 409 listing_closed, or 409 waiting_for_check while staff look at a changed text; 409 already_applied after the publisher declined, or after withdrawing three times; 429 rate_limited with Retry-After after 20 applications in 24 hours; and 404 not_found for a listing the caller may not see, and for their own.")]
    [ProducesResponseType<OwnApplicationResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ApplyToOpportunityAsync(Guid opportunityId, ApplyToOpportunityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(
            await applyToOpportunityHandler.HandleAsync(opportunityId, request.Introduction, cancellationToken),
            own => Ok(OwnApplicationResponse.From(own)));
    }

    /// <summary>Accepts an application.</summary>
    [HttpPost("{applicationId:guid}/accept", Name = "AcceptApplication")]
    [EndpointSummary("Accept an application to your opportunity. Requires discovery:use.")]
    [EndpointDescription("Opens a private chat of the two people, or continues the one they have, and tells the applicant. It works after the listing closed as well, and several people can be accepted. The listing stays open until it is closed. Accepting again gives the same answer. Returns 409 application_closed when it was declined or withdrawn, and 404 not_found for any other application.")]
    [ProducesResponseType<AcceptApplicationResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AcceptApplicationAsync(Guid opportunityId, Guid applicationId,
        CancellationToken cancellationToken) =>
        this.Answer(await acceptApplicationHandler.HandleAsync(opportunityId, applicationId, cancellationToken),
            chat => Ok(new AcceptApplicationResponse(chat)));

    /// <summary>Declines an application.</summary>
    [HttpPost("{applicationId:guid}/decline", Name = "DeclineApplication")]
    [EndpointSummary("Decline an application to your opportunity. Requires discovery:use.")]
    [EndpointDescription("No chat opens. The applicant is told, without a reason, and cannot apply to this listing again. Declining again gives the same answer. Returns 409 application_closed when it was accepted or withdrawn, and 404 not_found for any other application.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeclineApplicationAsync(Guid opportunityId, Guid applicationId,
        CancellationToken cancellationToken) =>
        this.Answer(await declineApplicationHandler.HandleAsync(opportunityId, applicationId, cancellationToken));

    /// <summary>Takes back an application.</summary>
    [HttpPost("{applicationId:guid}/withdraw", Name = "WithdrawApplication")]
    [EndpointSummary("Take back your application. Requires discovery:use.")]
    [EndpointDescription("It disappears for the publisher, who is not told. The person can apply again, three times in all. It works whatever became of the listing. Withdrawing again gives the same answer. Returns 409 application_closed when the publisher answered it, and 404 not_found for any other application.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> WithdrawApplicationAsync(Guid opportunityId, Guid applicationId,
        CancellationToken cancellationToken) =>
        this.Answer(await withdrawApplicationHandler.HandleAsync(opportunityId, applicationId, cancellationToken));
}
