using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Application.Features.Registration.StartRegistration;

namespace WeCan.Api.Features.Registration.StartRegistration;

/// <summary>HTTP entry points for registration.</summary>
[ApiController]
[Route("api/v1/registration")]
public sealed class RegistrationController(StartRegistrationHandler handler) : ControllerBase
{
    /// <summary>
    /// Starts email registration. A reviewed anonymous endpoint under decision 0003, limited per client address and
    /// per destination.
    /// </summary>
    [HttpPost("start", Name = "StartRegistration")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.RegistrationStart)]
    [RequestSizeLimit(4096)]
    [Consumes("application/json")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [EndpointSummary("Start email registration and send a six-digit code. The response never reveals whether the address is registered.")]
    [ProducesResponseType<StartRegistrationResponse>(StatusCodes.Status202Accepted, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> StartRegistrationAsync(StartRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await handler.HandleAsync(
            new StartRegistrationCommand(request.Method, request.Email, request.PhoneNumber), cancellationToken);
        switch (result)
        {
            case StartRegistrationResult.Accepted accepted:
                return Accepted(new StartRegistrationResponse(accepted.RegistrationId, accepted.MaskedDestination,
                    "email", "verifyOtp", (int)accepted.CodeExpiresIn.TotalSeconds,
                    (int)accepted.ResendAvailableIn.TotalSeconds));
            case StartRegistrationResult.Invalid:
                return Problem(statusCode: StatusCodes.Status400BadRequest);
            case StartRegistrationResult.RateLimited limited:
                Response.Headers.RetryAfter = Math.Ceiling(limited.RetryAfter.TotalSeconds)
                    .ToString(CultureInfo.InvariantCulture);
                return Problem(statusCode: StatusCodes.Status429TooManyRequests);
            case StartRegistrationResult.DeliveryUnavailable:
                return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            default:
                throw new InvalidOperationException("Unexpected registration outcome.");
        }
    }
}
