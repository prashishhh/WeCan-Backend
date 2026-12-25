using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.DecideSignUpReview;
using WeCan.Api.Features.Moderation.GetSignUpReview;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.DecideSignUpReview;
using WeCan.Application.Features.Moderation.GetSignUpReview;

namespace WeCan.Api.Features.Moderation;

/// <summary>Sign-ups and new accounts that match a banned person.</summary>
[ApiController]
[Route("api/v1/staff/sign-up-reviews/{reviewId:guid}")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class SignUpReviewsController(GetSignUpReviewHandler getSignUpReviewHandler,
    DecideSignUpReviewHandler decideSignUpReviewHandler) : ControllerBase
{
    /// <summary>Opens a match with a banned person.</summary>
    [HttpGet(Name = "GetSignUpReview")]
    [EndpointSummary("Staff: open a match with a banned person.")]
    [EndpointDescription("Shows which kind of contact matched, the earlier ban with who set it and why, and what the person wrote. It never shows a contact. accountId is set when an account was opened with a banned person's phone number, which stops nobody. Opening it is recorded. Returns 404 not_found once it is decided, the ban ended or its time is over, and for people that only somebody else on the team may handle.")]
    [ProducesResponseType<SignUpReviewResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetSignUpReviewAsync(Guid reviewId, CancellationToken cancellationToken) =>
        await getSignUpReviewHandler.HandleAsync(reviewId, cancellationToken) switch
        {
            GetSignUpReviewResult.Found found => Ok(SignUpReviewResponse.From(found.Review)),
            GetSignUpReviewResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetSignUpReviewResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected review outcome.")
        };

    /// <summary>Answers a match with a banned person.</summary>
    [HttpPost("decision", Name = "DecideSignUpReview")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Manager only: answer a match with a banned person.")]
    [EndpointDescription("different_person removes the kept codes of the contacts that matched, so the person can sign up. match_stays keeps a stopped sign-up stopped. ban_ends ends the ban and removes everything kept about it. No answer changes the new account. Needs an authenticator code from the last 10 minutes (403 confirmation_required). Returns 409 other_person_needed when the caller set the ban, a sign-up was stopped and another manager may decide, 400 invalid_input with the field, 404 not_found for a match that does not wait any more, and 403 conflict_of_interest.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DecideSignUpReviewAsync(Guid reviewId, DecideSignUpReviewRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await decideSignUpReviewHandler.HandleAsync(reviewId, request.Answer,
            request.Reason, cancellationToken));
    }
}
