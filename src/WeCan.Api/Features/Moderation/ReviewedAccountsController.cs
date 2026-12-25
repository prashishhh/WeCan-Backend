using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.FindAccount;
using WeCan.Api.Features.Moderation.RequireNewName;
using WeCan.Api.Features.Moderation.ReviewAccount;
using WeCan.Api.Features.Moderation.SuspendAccount;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.BanAccount;
using WeCan.Application.Features.Moderation.FindAccount;
using WeCan.Application.Features.Moderation.LiftAccountRestriction;
using WeCan.Application.Features.Moderation.RequireNewName;
using WeCan.Application.Features.Moderation.ReviewAccount;
using WeCan.Application.Features.Moderation.SuspendAccount;
using WeCan.Application.Features.Moderation.WarnAccount;

namespace WeCan.Api.Features.Moderation;

/// <summary>Accounts of the app as staff see them, and what staff decide about them.</summary>
/// <remarks>
/// Nobody decides about themselves. Staff also leave their connections and the team to a manager. These answer 403
/// <c>conflict_of_interest</c>.
/// </remarks>
[ApiController]
[Route("api/v1/staff/accounts")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ReviewedAccountsController(FindAccountHandler findAccountHandler,
    ReviewAccountHandler reviewAccountHandler, WarnAccountHandler warnAccountHandler,
    RequireNewNameHandler requireNewNameHandler,
    SuspendAccountHandler suspendAccountHandler, BanAccountHandler banAccountHandler,
    LiftAccountRestrictionHandler liftAccountRestrictionHandler) : ControllerBase
{
    /// <summary>Finds an account.</summary>
    [HttpPost("search", Name = "FindAccount")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: find an account by its whole username, email address or phone number.")]
    [EndpointDescription("Only a confirmed address or number is found, and part of one finds nothing. A phone number needs its country code, for example +977. account is null when nothing matches. The answer never holds a contact. Returns 400 invalid_input when the text is none of the three.")]
    [ProducesResponseType<FindAccountResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> FindAccountAsync(FindAccountRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await findAccountHandler.HandleAsync(request.Query, cancellationToken) switch
        {
            FindAccountResult.Searched searched =>
                Ok(new FindAccountResponse(FoundAccountResponse.From(searched.Account))),
            FindAccountResult.Invalid => StaffProblems.Invalid(this, "query"),
            FindAccountResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected account search outcome.")
        };
    }

    /// <summary>Opens an account.</summary>
    [HttpGet("{userId:guid}", Name = "ReviewAccount")]
    [EndpointSummary("Staff: open an account with its past reports and decisions.")]
    [EndpointDescription("Holds the public profile, the restriction in force and the history. It never holds a contact, a birth date or a chat. Opening an account is recorded. Returns 404 not_found, and 403 conflict_of_interest when only somebody else on the team may open it.")]
    [ProducesResponseType<AccountReviewResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ReviewAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        await reviewAccountHandler.HandleAsync(userId, cancellationToken) switch
        {
            ReviewAccountResult.Found found => Ok(AccountReviewResponse.From(found.Account, found.Photos)),
            ReviewAccountResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            ReviewAccountResult.ConflictOfInterest => DecisionProblems.ConflictOfInterest(this),
            ReviewAccountResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected account review outcome.")
        };

    /// <summary>Warns a person.</summary>
    [HttpPost("{userId:guid}/warnings", Name = "WarnAccount")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: warn a person that they broke a rule.")]
    [EndpointDescription("The person gets a notification in the app and an email with the rule. Nothing else changes for them. caseId closes the report case it answers. Returns 400 invalid_input with the field, 404 not_found for an unknown account or a case about somebody else, and 403 conflict_of_interest.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> WarnAccountAsync(Guid userId, AccountActionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await warnAccountHandler.HandleAsync(
            new AccountActionCommand(userId, request.CaseId, request.Rule, request.Reason), cancellationToken));
    }

    /// <summary>Takes a name away that breaks a rule.</summary>
    [HttpPost("{userId:guid}/name-requirement", Name = "RequireNewName")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: make a person choose a new display name or username.")]
    [EndpointDescription("The name is gone at once: others see the display name \"WeCan user\", or a username without a meaning. The person gets a notification and an email with the rule, and chooses a new name without the usual wait. The refused name is not accepted again, and a refused username stays unavailable to everybody. caseId closes the report case it answers. Returns 409 already_required while the person has not chosen yet, 400 invalid_input with the field, 404 not_found for an unknown account or a case about somebody else, and 403 conflict_of_interest.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RequireNewNameAsync(Guid userId, RequireNewNameRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await requireNewNameHandler.HandleAsync(
            new AccountActionCommand(userId, request.CaseId, request.Rule, request.Reason), request.Name,
            cancellationToken));
    }

    /// <summary>Suspends an account.</summary>
    [HttpPost("{userId:guid}/suspension", Name = "SuspendAccount")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: suspend an account for 1 to 90 days.")]
    [EndpointDescription("The person is signed out everywhere at once, hidden from others and cannot sign in. They get an email with the rule and the end. The suspension ends by itself within an hour after that time. An account that is deactivated or waits for its deletion stays so, and is suspended if the person comes back. caseId closes the report case it answers. Returns 409 already_restricted for a suspended or banned account: lift a suspension first to change its length. Returns 400 invalid_input with the field, 404 not_found for an unknown account or a case about somebody else, and 403 conflict_of_interest.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SuspendAccountAsync(Guid userId, SuspendAccountRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await suspendAccountHandler.HandleAsync(
            new AccountActionCommand(userId, request.CaseId, request.Rule, request.Reason), request.Days,
            cancellationToken));
    }

    /// <summary>Bans an account.</summary>
    [HttpPost("{userId:guid}/ban", Name = "BanAccount")]
    [Authorize(Policy = Policies.ManageStaff)]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff, manager only: ban an account for good.")]
    [EndpointDescription("Works like a suspension without an end, and replaces one. Returns 403 confirmation_required when the last authenticator code is older than 10 minutes, 409 already_restricted for a banned account, 400 invalid_input with the field, 404 not_found for an unknown account or a case about somebody else, and 403 conflict_of_interest for the manager's own account.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> BanAccountAsync(Guid userId, AccountActionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await banAccountHandler.HandleAsync(
            new AccountActionCommand(userId, request.CaseId, request.Rule, request.Reason), cancellationToken));
    }

    /// <summary>Ends a suspension early or takes a ban back.</summary>
    [HttpPost("{userId:guid}/restriction-lift", Name = "LiftAccountRestriction")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: lift a suspension. Manager only: take a ban back.")]
    [EndpointDescription("The person can sign in again and gets an email. Their profile stays hidden until they show it again. Taking a ban back needs a manager and an authenticator code from the last 10 minutes (403 forbidden or confirmation_required). Returns 409 not_restricted when nothing is in force, 400 invalid_input for a missing reason, 404 not_found and 403 conflict_of_interest.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> LiftAccountRestrictionAsync(Guid userId, StaffReasonRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await liftAccountRestrictionHandler.HandleAsync(userId, request.Reason,
            cancellationToken));
    }
}
