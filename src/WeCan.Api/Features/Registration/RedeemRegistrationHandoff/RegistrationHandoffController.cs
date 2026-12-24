using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Registration.RedeemRegistrationHandoff;
using WeCan.Application.Features.Registration.RedeemRegistrationHandoff;

namespace WeCan.Api.Features.Registration.RedeemRegistrationHandoff;

/// <summary>
/// Exchanges the one-time code from a Google or Apple sign-up for a registration token. A reviewed anonymous
/// endpoint: the code is useless without the PKCE verifier that only the app holds, works once and for two minutes,
/// and attempts are rate limited per client address.
/// </summary>
/// <remarks>
/// Provider sign-up starts on the token server's sign-in page, so the route answers 404 without the token server.
/// </remarks>
[ApiController]
[Route("api/v1/registration")]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RegistrationHandoffController(
    RedeemRegistrationHandoffHandler redeemRegistrationHandoffHandler) : ControllerBase
{
    /// <summary>Redeems a provider sign-up code for a registration token.</summary>
    [HttpPost("provider-handoff", Name = "RedeemRegistrationHandoff")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.RegistrationVerify)]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [EndpointSummary("Exchange a Google or Apple sign-up code and the app's PKCE verifier for a 30-minute registration token.")]
    [EndpointDescription("After a new person signs in with Google on the sign-in page, the browser returns to the app's registered return address with registration_code and state instead of an authorization code. The app checks state, then sends the code with the code_verifier of the same authorization request. The code works once and for 2 minutes; a wrong verifier also ends it. The token continues sign-up at personal details, username and consents, and completion takes no password. An unknown, used, expired or mismatched code returns 400 invalid_or_expired_code.")]
    [ProducesResponseType<RedeemRegistrationHandoffResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> RedeemRegistrationHandoffAsync(RedeemRegistrationHandoffRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await redeemRegistrationHandoffHandler.HandleAsync(
            new RedeemRegistrationHandoffCommand(request.RegistrationCode, request.CodeVerifier), cancellationToken);
        return result switch
        {
            RedeemRegistrationHandoffResult.Redeemed redeemed => Ok(new RedeemRegistrationHandoffResponse("verified",
                "resumeRegistration", redeemed.RegistrationToken, redeemed.TokenExpiresAt.UtcDateTime,
                redeemed.DraftExpiresAt.UtcDateTime)),
            RedeemRegistrationHandoffResult.Rejected or RedeemRegistrationHandoffResult.Invalid =>
                CodedProblem(StatusCodes.Status400BadRequest, "invalid_or_expired_code"),
            _ => throw new InvalidOperationException("Unexpected handoff outcome.")
        };
    }

    // A Problem Details response with a stable code more specific than the one implied by the status.
    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
