using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Registration.CompleteRegistration;
using WeCan.Api.Features.Registration.RequestSignUpReview;
using WeCan.Api.Features.Registration.SaveRegistrationConsents;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Registration.RequestSignUpReview;
using WeCan.Application.Features.Registration.SaveRegistrationConsents;

namespace WeCan.Api.Features.Registration;

/// <summary>
/// The last registration steps: consent decisions and account creation. Only the registration credential of the
/// draft can authorize them; an account access token cannot.
/// </summary>
[ApiController]
[Route("api/v1/registration")]
[Authorize(Policy = Policies.EditRegistration)]
[EnableRateLimiting(RateLimits.RegistrationProfile)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class RegistrationCompletionController(
    SaveRegistrationConsentsHandler saveRegistrationConsentsHandler,
    CompleteRegistrationHandler completeRegistrationHandler,
    RequestSignUpReviewHandler requestSignUpReviewHandler) : ControllerBase
{
    /// <summary>Where the new account's profile is read after sign-in.</summary>
    private const string CurrentUserLocation = "/api/v1/users/me";

    /// <summary>Replaces the draft's consent decisions with the submitted set.</summary>
    [HttpPut("consents", Name = "SaveRegistrationConsents")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Save the applicant's decisions on the current terms, privacy notice and optional marketing.")]
    [EndpointDescription("Send every decision each time: terms accept and privacy acknowledge are required; marketing accept or decline is optional and absent means no opt-in. The server records the times. A version replaced by a newer material version returns consent_outdated. If terms or privacy is not published, consent_unavailable (503).")]
    [ProducesResponseType<SaveRegistrationConsentsResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> SaveRegistrationConsentsAsync(SaveRegistrationConsentsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Request.Query.Count != 0)
        {
            return BadRequest();
        }

        var outcome = await saveRegistrationConsentsHandler.HandleAsync(new SaveRegistrationConsentsCommand(
            request.Decisions?.Select(decision => decision is null ? null! : new ConsentDecisionInput(
                decision.DocumentId, decision.Version, decision.Action)).ToArray()), cancellationToken);
        return outcome switch
        {
            ConsentsOutcome.Saved saved => Ok(new SaveRegistrationConsentsResponse(saved.Decisions
                .Select(decision => new SavedConsentResponse(decision.DocumentId, decision.DocumentType,
                    decision.Version, decision.ActionName, decision.RecordedAt.UtcDateTime))
                .ToArray(), "complete")),
            ConsentsOutcome.VerificationRequired => Challenge(RegistrationAuthentication.SchemeName),
            ConsentsOutcome.Invalid => Problem(statusCode: StatusCodes.Status400BadRequest),
            ConsentsOutcome.StepRequired => CodedProblem(StatusCodes.Status409Conflict, "step_required"),
            ConsentsOutcome.Outdated => CodedProblem(StatusCodes.Status409Conflict, "consent_outdated"),
            ConsentsOutcome.Unavailable => CodedProblem(StatusCodes.Status503ServiceUnavailable, "consent_unavailable"),
            _ => throw new InvalidOperationException("Unexpected consent outcome.")
        };
    }

    /// <summary>Creates the account from the finished draft.</summary>
    [HttpPost("complete", Name = "CompleteRegistration")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Set the password, if the sign-up has one, and create the account. The person signs in afterwards; no session is issued.")]
    [EndpointDescription("Email and phone sign-ups send a password: 15–128 characters, any characters, not on the blocked-password list. Google and Apple sign-ups send an empty object and sign in through their provider; a password for one returns password_not_accepted. Every step is rechecked. Conflicts return step_required, consent_outdated, username_unavailable, identity_conflict or review_required; nothing is created. With review_required the team has to look at the sign-up first: reviewStatus is none (ask with POST /registration/review), waiting or refused. After success the registration token stops working.")]
    [ProducesResponseType<CompleteRegistrationResponse>(StatusCodes.Status201Created, "application/json")]
    public async Task<IActionResult> CompleteRegistrationAsync(CompleteRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Request.Query.Count != 0)
        {
            return BadRequest();
        }

        var outcome = await completeRegistrationHandler.HandleAsync(request.Password, cancellationToken);
        return outcome switch
        {
            CompletionOutcome.Completed => Created(CurrentUserLocation,
                new CompleteRegistrationResponse("active", "signIn")),
            CompletionOutcome.VerificationRequired => Challenge(RegistrationAuthentication.SchemeName),
            CompletionOutcome.PasswordRejected rejected => CodedProblem(StatusCodes.Status400BadRequest,
                rejected.Problem switch
                {
                    PasswordProblem.TooShort => "password_too_short",
                    PasswordProblem.TooLong => "password_too_long",
                    PasswordProblem.Blocked => "password_blocked",
                    _ => "invalid_input"
                }),
            CompletionOutcome.StepRequired => CodedProblem(StatusCodes.Status409Conflict, "step_required"),
            CompletionOutcome.ConsentOutdated => CodedProblem(StatusCodes.Status409Conflict, "consent_outdated"),
            CompletionOutcome.UsernameUnavailable => CodedProblem(StatusCodes.Status409Conflict, "username_unavailable"),
            CompletionOutcome.IdentityConflict => CodedProblem(StatusCodes.Status409Conflict, "identity_conflict"),
            CompletionOutcome.ReviewRequired required => ReviewRequired(required.StateCode),
            CompletionOutcome.PasswordNotAccepted => CodedProblem(StatusCodes.Status400BadRequest,
                "password_not_accepted"),
            _ => throw new InvalidOperationException("Unexpected completion outcome.")
        };
    }

    /// <summary>Asks the team to look at a sign-up that was stopped.</summary>
    [HttpPost("review", Name = "RequestSignUpReview")]
    [Consumes("application/json")]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Ask the team to look at a sign-up that answered review_required.")]
    [EndpointDescription("explanation is up to 1,000 characters. Asking again while one waits changes nothing. The answer shows when the person completes a sign-up again with the same contact. Returns 409 review_not_needed when nothing stops the sign-up, and 409 review_refused during the 30 days after a refusal.")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> RequestSignUpReviewAsync(RequestSignUpReviewRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await requestSignUpReviewHandler.HandleAsync(request.Explanation, cancellationToken) switch
        {
            RequestSignUpReviewResult.Waiting => Accepted(),
            RequestSignUpReviewResult.Invalid => CodedProblem(StatusCodes.Status400BadRequest, "invalid_input"),
            RequestSignUpReviewResult.VerificationRequired => Challenge(RegistrationAuthentication.SchemeName),
            RequestSignUpReviewResult.NotNeeded => CodedProblem(StatusCodes.Status409Conflict, "review_not_needed"),
            RequestSignUpReviewResult.Refused => CodedProblem(StatusCodes.Status409Conflict, "review_refused"),
            _ => throw new InvalidOperationException("Unexpected review outcome.")
        };
    }

    private ObjectResult ReviewRequired(string state)
    {
        var answer = CodedProblem(StatusCodes.Status409Conflict, "review_required");
        ((ProblemDetails)answer.Value!).Extensions["reviewStatus"] = state;
        return answer;
    }

    // A Problem Details response with a stable code more specific than the one implied by the status.
    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
