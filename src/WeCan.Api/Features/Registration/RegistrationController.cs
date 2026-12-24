using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Registration.ResendRegistrationOtp;
using WeCan.Api.Features.Registration.StartRegistration;
using WeCan.Api.Features.Registration.VerifyRegistrationOtp;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Application.Features.Registration.VerifyRegistrationOtp;

namespace WeCan.Api.Features.Registration;

/// <summary>
/// HTTP entry points for registration. Start, verify and resend are the reviewed anonymous endpoints under decision
/// 0003. Each is rate limited per client address, and sends are also limited per destination.
/// </summary>
[ApiController]
[Route("api/v1/registration")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RegistrationController(
    StartRegistrationHandler startRegistrationHandler,
    VerifyRegistrationOtpHandler verifyRegistrationOtpHandler,
    ResendRegistrationOtpHandler resendRegistrationOtpHandler) : ControllerBase
{
    private const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>Starts email or phone registration and sends a code by email or WhatsApp.</summary>
    [HttpPost("start", Name = "StartRegistration")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.RegistrationSend)]
    [SharedRateLimit(nameof(RateLimits.SharedSendsPerAddress), PerInstallation = true)]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [EndpointSummary("Start email or phone registration and send a six-digit code by email or WhatsApp. The response never reveals whether the address or number is registered.")]
    [ProducesResponseType<CodeSentResponse>(StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> StartRegistrationAsync(StartRegistrationRequest request,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return CodeSent(await startRegistrationHandler.HandleAsync(new StartRegistrationCommand(request.Method,
            request.Email, request.PhoneNumber, idempotencyKey), cancellationToken));
    }

    /// <summary>Checks the code and returns the next step decided by the server.</summary>
    [HttpPost("verify-otp", Name = "VerifyRegistrationOtp")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.RegistrationVerify)]
    [SharedRateLimit(nameof(RateLimits.SharedVerifiesPerAddress))]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [EndpointSummary("Check a registration code. A new or resumed draft receives a 30-minute registration token; an existing account is sent to sign-in.")]
    [ProducesResponseType<VerifyRegistrationOtpResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> VerifyRegistrationOtpAsync(VerifyRegistrationOtpRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await verifyRegistrationOtpHandler.HandleAsync(
            new VerifyRegistrationOtpCommand(request.RegistrationId, request.Otp), cancellationToken);
        return result switch
        {
            VerifyRegistrationOtpResult.Verified { Resumed: false } verified => Ok(new VerifyRegistrationOtpResponse(
                "verified", "personalDetails", verified.RegistrationToken, verified.TokenExpiresAt.UtcDateTime,
                verified.DraftExpiresAt.UtcDateTime)),
            VerifyRegistrationOtpResult.Verified resumed => Ok(new VerifyRegistrationOtpResponse(
                "registrationPending", "resumeRegistration", resumed.RegistrationToken,
                resumed.TokenExpiresAt.UtcDateTime, resumed.DraftExpiresAt.UtcDateTime)),
            VerifyRegistrationOtpResult.AccountExists => Ok(new VerifyRegistrationOtpResponse("accountExists",
                "signIn")),
            VerifyRegistrationOtpResult.InvalidOrExpiredCode =>
                CodedProblem(StatusCodes.Status400BadRequest, "invalid_or_expired_code"),
            VerifyRegistrationOtpResult.Invalid => Problem(statusCode: StatusCodes.Status400BadRequest),
            _ => throw new InvalidOperationException("Unexpected verification outcome.")
        };
    }

    /// <summary>Sends a fresh code to the draft's own address or number, over the same channel.</summary>
    [HttpPost("resend-otp", Name = "ResendRegistrationOtp")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.RegistrationSend)]
    [SharedRateLimit(nameof(RateLimits.SharedSendsPerAddress))]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [EndpointSummary("Send a fresh code to the address or number of an unverified draft, over the same channel. Earlier codes stop working; the destination cannot be changed.")]
    [ProducesResponseType<CodeSentResponse>(StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> ResendRegistrationOtpAsync(ResendRegistrationOtpRequest request,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return CodeSent(await resendRegistrationOtpHandler.HandleAsync(
            new ResendRegistrationOtpCommand(request.RegistrationId, idempotencyKey), cancellationToken));
    }

    private IActionResult CodeSent(SendCodeResult result)
    {
        switch (result)
        {
            case SendCodeResult.Accepted accepted:
                return Accepted(new CodeSentResponse(accepted.RegistrationId, accepted.MaskedDestination,
                    accepted.Channel switch
                    {
                        DeliveryChannel.Email => "email",
                        DeliveryChannel.WhatsApp => "whatsapp",
                        _ => throw new InvalidOperationException("Unexpected delivery channel.")
                    },
                    "verifyOtp", (int)accepted.CodeExpiresIn.TotalSeconds, (int)accepted.ResendAvailableIn.TotalSeconds));
            case SendCodeResult.Invalid:
                return Problem(statusCode: StatusCodes.Status400BadRequest);
            case SendCodeResult.RegistrationExpired:
                return CodedProblem(StatusCodes.Status400BadRequest, "registration_expired");
            case SendCodeResult.RateLimited limited:
                Response.Headers.RetryAfter = Math.Ceiling(limited.RetryAfter.TotalSeconds)
                    .ToString(CultureInfo.InvariantCulture);
                return Problem(statusCode: StatusCodes.Status429TooManyRequests);
            case SendCodeResult.DeliveryUnavailable:
                return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            case SendCodeResult.KeyReused:
                return CodedProblem(StatusCodes.Status409Conflict, "idempotency_key_reused");
            case SendCodeResult.InProgress:
                Response.Headers.RetryAfter = "1";
                return CodedProblem(StatusCodes.Status409Conflict, "request_in_progress");
            default:
                throw new InvalidOperationException("Unexpected send outcome.");
        }
    }

    // A Problem Details response with a stable code more specific than the one implied by the status.
    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
