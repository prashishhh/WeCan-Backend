using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Users.ReceiveAppleNotification;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Users.ReceiveAppleNotification;

namespace WeCan.Api.Features.Users.ReceiveAppleNotification;

/// <summary>
/// Apple's server-to-server notifications for Sign in with Apple, which Apple requires every services identifier to
/// register. Apple calls this route when a person stops using Sign in with Apple for WeCan, deletes their Apple ID, or
/// turns forwarding to their private relay address on or off.
/// </summary>
/// <remarks>
/// Reviewed anonymous endpoint: Apple's servers carry no WeCan credential. The body's signed token is the only input
/// and is accepted only when Apple signed it for WeCan; the changes it can cause only end access. The route is rate
/// limited per client address and answers 404 while the token server or Apple sign-in is off.
/// </remarks>
[ApiController]
[Route("api/v1/apple/notifications")]
[AllowAnonymous]
[RequiresTokenServer]
[EnableRateLimiting(RateLimits.AppleNotifications)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class AppleNotificationsController(
    ReceiveAppleNotificationHandler receiveAppleNotificationHandler,
    ExternalSignInAvailability availability) : ControllerBase
{
    /// <summary>Receives one notification from Apple.</summary>
    [HttpPost(Name = "ReceiveAppleNotification")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Receive a Sign in with Apple notification from Apple's servers.")]
    [EndpointDescription("Apple posts {\"payload\": \"<signed token>\"}. The token must be signed by Apple with RS256, issued by https://appleid.apple.com for WeCan's services identifier (or the app's bundle identifier) within the last day. consent-revoked signs out every device of the account linked to the Apple ID; the link stays. account-delete removes the Apple link when the account has another way to sign in, and otherwise schedules the account's deletion in 30 days; every device is signed out either way and the account's email gets a notice. email-enabled, email-disabled and unknown types change nothing. Any valid notification gets 200, also when no account is linked; anything else gets 400. Not called by the app. Returns 404 when Apple sign-in is not configured.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReceiveAppleNotificationAsync(AppleNotificationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!availability.Apple)
        {
            return NotFound();
        }

        return await receiveAppleNotificationHandler.HandleAsync(
                new ReceiveAppleNotificationCommand(request.Payload), cancellationToken) switch
        {
            ReceiveAppleNotificationResult.Accepted => Ok(),
            ReceiveAppleNotificationResult.Rejected => Problem(statusCode: StatusCodes.Status400BadRequest),
            _ => throw new InvalidOperationException("Unexpected notification outcome.")
        };
    }
}
