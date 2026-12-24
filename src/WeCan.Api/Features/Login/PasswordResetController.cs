using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login.CompletePasswordReset;
using WeCan.Api.Features.Login.StartPasswordReset;
using WeCan.Api.Features.Login.VerifyPasswordResetOtp;
using WeCan.Application.Features.Login.CompletePasswordReset;
using WeCan.Application.Features.Login.StartPasswordReset;
using WeCan.Application.Features.Login.VerifyPasswordResetOtp;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Registration.Delivery;

namespace WeCan.Api.Features.Login;

/// <summary>
/// HTTP entry points for a forgotten password: ask for a code, check it, set the new password. These are reviewed
/// anonymous endpoints, limited per client address on each server and, for sends and code checks, across servers.
/// </summary>
/// <remarks>
/// No answer reveals whether an account has an email address or phone number. With the token server off the routes
/// answer 404, because a password is only used through its sign-in page.
/// </remarks>
[ApiController]
[Route("api/v1/password-reset")]
[AllowAnonymous]
[RequiresTokenServer]
[EnableRateLimiting(RateLimits.PasswordReset)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class PasswordResetController(
    StartPasswordResetHandler startPasswordResetHandler,
    VerifyPasswordResetOtpHandler verifyPasswordResetOtpHandler,
    CompletePasswordResetHandler completePasswordResetHandler) : ControllerBase
{
    /// <summary>Asks for a reset code for the email address or phone number the person signs in with.</summary>
    [HttpPost("start", Name = "StartPasswordReset")]
    [SharedRateLimit(nameof(RateLimits.SharedPasswordResetSendsPerAddress))]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [EndpointSummary("Ask for a six-digit password reset code by email or WhatsApp. The response never reveals whether an account has the address or number.")]
    [EndpointDescription("Send login as an email address or an international mobile number with its country code. When an active account has it as its verified contact, a code that works for ten minutes is sent to that contact in the background and earlier reset codes stop working. Every answer is the same otherwise. Codes count toward the same per-address and per-number send limits as sign-up codes: one per minute, five per hour and ten per day. A phone number gets 503 delivery_unavailable while WhatsApp is not configured.")]
    [ProducesResponseType<PasswordResetStartedResponse>(StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> StartPasswordResetAsync(StartPasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await startPasswordResetHandler.HandleAsync(new StartPasswordResetCommand(request.Login),
            cancellationToken);
        switch (result)
        {
            case StartPasswordResetResult.Accepted accepted:
                return Accepted(new PasswordResetStartedResponse(accepted.ResetId, accepted.MaskedDestination,
                    accepted.Channel switch
                    {
                        DeliveryChannel.Email => "email",
                        DeliveryChannel.WhatsApp => "whatsapp",
                        _ => throw new InvalidOperationException("Unexpected delivery channel.")
                    },
                    "verifyOtp", (int)accepted.CodeExpiresIn.TotalSeconds,
                    (int)accepted.ResendAvailableIn.TotalSeconds));
            case StartPasswordResetResult.Invalid:
                return Problem(statusCode: StatusCodes.Status400BadRequest);
            case StartPasswordResetResult.RateLimited limited:
                Response.Headers.RetryAfter = Math.Max(1, Math.Ceiling(limited.RetryAfter.TotalSeconds))
                    .ToString(CultureInfo.InvariantCulture);
                return Problem(statusCode: StatusCodes.Status429TooManyRequests);
            case StartPasswordResetResult.DeliveryUnavailable:
                return CodedProblem(StatusCodes.Status503ServiceUnavailable, "delivery_unavailable");
            default:
                throw new InvalidOperationException("Unexpected reset request outcome.");
        }
    }

    /// <summary>Checks a reset code and returns a single-use reset token.</summary>
    [HttpPost("verify-otp", Name = "VerifyPasswordResetOtp")]
    [SharedRateLimit(nameof(RateLimits.SharedPasswordResetVerifiesPerAddress))]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [EndpointSummary("Check a password reset code. A correct code returns a single-use reset token that works for ten minutes.")]
    [EndpointDescription("Each code allows five wrong guesses, then stops working. A wrong code, an expired or used code and an unknown resetId all answer 400 invalid_or_expired_code. A correct code also ends any earlier reset token of the account.")]
    [ProducesResponseType<VerifyPasswordResetOtpResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> VerifyPasswordResetOtpAsync(VerifyPasswordResetOtpRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await verifyPasswordResetOtpHandler.HandleAsync(
            new VerifyPasswordResetOtpCommand(request.ResetId, request.Otp), cancellationToken);
        return result switch
        {
            VerifyPasswordResetOtpResult.Verified verified => Ok(new VerifyPasswordResetOtpResponse(
                verified.ResetToken, verified.ExpiresAt.UtcDateTime, "setPassword")),
            VerifyPasswordResetOtpResult.InvalidOrExpiredCode =>
                CodedProblem(StatusCodes.Status400BadRequest, "invalid_or_expired_code"),
            VerifyPasswordResetOtpResult.Invalid => Problem(statusCode: StatusCodes.Status400BadRequest),
            _ => throw new InvalidOperationException("Unexpected reset code outcome.")
        };
    }

    /// <summary>Sets the new password with a reset token and signs out every device of the account.</summary>
    [HttpPost("complete", Name = "CompletePasswordReset")]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [EndpointSummary("Set a new password with a reset token. Every device of the account is signed out, and the account's email address is told.")]
    [EndpointDescription("The password follows the sign-up rules: 15 to 128 characters and not a common or leaked password. A refused password answers 400 password_too_short, password_too_long or password_blocked and the token keeps working until it expires. An unknown, used or expired token answers 400 invalid_or_expired_reset_token: start again. No session is issued; the person signs in with the new password.")]
    [ProducesResponseType<CompletePasswordResetResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> CompletePasswordResetAsync(CompletePasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await completePasswordResetHandler.HandleAsync(
            new CompletePasswordResetCommand(request.ResetToken, request.Password), cancellationToken);
        return result switch
        {
            CompletePasswordResetResult.Completed => Ok(new CompletePasswordResetResponse("passwordChanged",
                "signIn")),
            CompletePasswordResetResult.InvalidOrExpiredToken =>
                CodedProblem(StatusCodes.Status400BadRequest, "invalid_or_expired_reset_token"),
            CompletePasswordResetResult.PasswordRejected rejected => CodedProblem(StatusCodes.Status400BadRequest,
                rejected.Problem switch
                {
                    PasswordProblem.TooShort => "password_too_short",
                    PasswordProblem.TooLong => "password_too_long",
                    PasswordProblem.Blocked => "password_blocked",
                    _ => "invalid_input"
                }),
            CompletePasswordResetResult.Invalid => Problem(statusCode: StatusCodes.Status400BadRequest),
            _ => throw new InvalidOperationException("Unexpected password reset outcome.")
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
