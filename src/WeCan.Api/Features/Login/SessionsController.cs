using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;
using WeCan.Api.Features.Login.ListSessions;
using WeCan.Application.Features.Login.ListSessions;
using WeCan.Application.Features.Login.SignOutCurrentSession;
using WeCan.Application.Features.Login.SignOutOtherSessions;
using WeCan.Application.Features.Login.SignOutSession;

namespace WeCan.Api.Features.Login;

/// <summary>
/// The caller's own signed-in devices: list them, sign one out, sign out this device, or sign out all others.
/// </summary>
/// <remarks>
/// Only a WeCan access token with the <c>sessions:manage</c> scope reaches these operations, and only for its own
/// account. A sign-out takes effect on the signed-out device's next request. With the token server off the routes
/// answer 404.
/// </remarks>
[ApiController]
[Route("api/v1/sessions")]
[Authorize(Policy = Policies.ManageOwnSessions)]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class SessionsController(ListSessionsHandler list, SignOutSessionHandler signOut,
    SignOutCurrentSessionHandler signOutCurrent, SignOutOtherSessionsHandler signOutOthers) : ControllerBase
{
    [HttpGet(Name = "ListSessions")]
    [EndpointSummary("List the devices signed in to your account. Requires sessions:manage.")]
    [EndpointDescription("Returns the live devices of the caller's account, most recently used first, with the device kind, sign-in and last-use times in UTC, and which one is making the request. No network addresses are returned. Requires a WeCan access token; an external provider's token or an inactive account gets 403.")]
    [ProducesResponseType<SessionsResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<SessionsResponse>> ListSessionsAsync(CancellationToken cancellationToken) =>
        await list.HandleAsync(cancellationToken) switch
        {
            ListSessionsResult.Found found => Ok(new SessionsResponse([.. found.Sessions.Select(session =>
                new SessionResponse(session.Id, session.DeviceLabel, session.SignedInAt, session.LastUsedAt,
                    session.Id == found.CurrentSessionId))])),
            ListSessionsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected list outcome.")
        };

    // Declared before the identifier route so the literal segments never parse as one.
    [HttpDelete("current", Name = "SignOutCurrentSession")]
    [EndpointSummary("Sign out this device. Requires sessions:manage.")]
    [EndpointDescription("Ends the session of the access token making the request. Its access and refresh tokens stop working at once, so the app discards them. Repeating the request gets 401, because the token no longer works.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SignOutCurrentSessionAsync(CancellationToken cancellationToken) =>
        Map(await signOutCurrent.HandleAsync(cancellationToken));

    [HttpDelete("others", Name = "SignOutOtherSessions")]
    [EndpointSummary("Sign out every other device. Requires sessions:manage.")]
    [EndpointDescription("Ends every live session of the caller's account except the one making the request. Repeating the request is harmless and also returns 204.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SignOutOtherSessionsAsync(CancellationToken cancellationToken) =>
        await signOutOthers.HandleAsync(cancellationToken) switch
        {
            SignOutOtherSessionsResult.SignedOut => NoContent(),
            SignOutOtherSessionsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected sign-out outcome.")
        };

    [HttpDelete("{sessionId:guid}", Name = "SignOutSession")]
    [EndpointSummary("Sign out one of your devices. Requires sessions:manage.")]
    [EndpointDescription("Ends the named session of the caller's account, which may be the calling device. A session of another account, an unknown one and one that already ended all return the same 404.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> SignOutSessionAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Map(await signOut.HandleAsync(sessionId, cancellationToken));

    private IActionResult Map(SignOutSessionResult result) => result switch
    {
        SignOutSessionResult.SignedOut => NoContent(),
        SignOutSessionResult.NotFound => NotFound(),
        SignOutSessionResult.Forbidden => Forbid(),
        _ => throw new InvalidOperationException("Unexpected sign-out outcome.")
    };
}
