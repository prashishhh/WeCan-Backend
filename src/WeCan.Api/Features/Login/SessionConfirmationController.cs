using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login.CompleteSessionConfirmation;
using WeCan.Api.Features.Login.StartSessionConfirmation;
using WeCan.Application.Features.Login.CompleteSessionConfirmation;
using WeCan.Application.Features.Login.StartSessionConfirmation;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Confirms who is using the calling device, so that it may make a change that needs a recent sign-in without
/// signing in a second time.
/// </summary>
/// <remarks>
/// Between the two operations the person proves who they are on the sign-in page (<see cref="SignInController"/>).
/// No session starts, and the device keeps its tokens, its sign-in time and its end. With the token server off the
/// routes answer 404.
/// </remarks>
[ApiController]
[Route("api/v1/sessions/current/confirmation")]
[Authorize(Policy = Policies.ManageOwnSessions)]
[RequiresTokenServer]
[EnableRateLimiting(RateLimits.SessionConfirmation)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class SessionConfirmationController(StartSessionConfirmationHandler start,
    CompleteSessionConfirmationHandler complete) : ControllerBase
{
    [HttpPost(Name = "StartSessionConfirmation")]
    [EndpointSummary("Start confirming who is using this device. Requires sessions:manage.")]
    [EndpointDescription("Used when a change answers 403 recent_sign_in_required. Returns a confirmation that works once and for 5 minutes; a newer one replaces it. The app then opens /connect/authorize in the system browser as for a sign-in, with a new state and PKCE challenge, and adds session_confirmation with this value and, to skip the page, provider=google or provider=apple. The person enters their password or uses Google or Apple, and the browser returns to the app's return address with confirmation_code and state. No device signs in, no email is sent and the tokens stay the same. Limited to 20 requests a minute per account, together with completing.")]
    [ProducesResponseType<SessionConfirmationResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<SessionConfirmationResponse>> StartSessionConfirmationAsync(
        CancellationToken cancellationToken) =>
        await start.HandleAsync(cancellationToken) switch
        {
            StartSessionConfirmationResult.Started started =>
                Ok(new SessionConfirmationResponse(started.Confirmation, started.ExpiresAt)),
            StartSessionConfirmationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected confirmation start outcome.")
        };

    [HttpPost("complete", Name = "CompleteSessionConfirmation")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Finish confirming who is using this device. Requires sessions:manage.")]
    [EndpointDescription("Sends the confirmation_code from the app's return address with the code_verifier of the request that opened the page, after the app checked state. The code works once and for 2 minutes, only for the device that started the confirmation; a wrong verifier also ends it. Until confirmedUntil, 10 minutes later, this device may delete or deactivate the account, remove Google or Apple and add a password as if it had just signed in. The session does not last longer, and its sign-in time stays the same. A wrong, used, expired or foreign code, and one from before a password reset, returns 400 confirmation_code_invalid.")]
    [ProducesResponseType<ConfirmedSessionResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ConfirmedSessionResponse>> CompleteSessionConfirmationAsync(
        CompleteSessionConfirmationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await complete.HandleAsync(new CompleteSessionConfirmationCommand(request.ConfirmationCode,
            request.CodeVerifier), cancellationToken) switch
        {
            CompleteSessionConfirmationResult.Confirmed confirmed => Ok(new ConfirmedSessionResponse(confirmed.Until)),
            CompleteSessionConfirmationResult.Rejected => InvalidCode(),
            CompleteSessionConfirmationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected confirmation outcome.")
        };
    }

    private ObjectResult InvalidCode()
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status400BadRequest);
        problem.Extensions["code"] = "confirmation_code_invalid";
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { "application/problem+json" }
        };
    }
}
