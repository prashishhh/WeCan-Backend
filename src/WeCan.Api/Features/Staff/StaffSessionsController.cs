using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Staff.ConfirmStaffIdentity;
using WeCan.Api.Features.Staff.GetCurrentStaff;
using WeCan.Api.Features.Staff.SignInStaff;
using WeCan.Application.Features.Staff.ConfirmStaffIdentity;
using WeCan.Application.Features.Staff.GetCurrentStaff;
using WeCan.Application.Features.Staff.SignInStaff;
using WeCan.Application.Features.Staff.SignOutStaff;

namespace WeCan.Api.Features.Staff;

/// <summary>Sign-in to the staff dashboard. It shares nothing with the sign-in of the app (decision 0006).</summary>
[ApiController]
[Route("api/v1/staff/sessions")]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class StaffSessionsController(SignInStaffHandler signInStaffHandler,
    GetCurrentStaffHandler getCurrentStaffHandler, ConfirmStaffIdentityHandler confirmStaffIdentityHandler,
    SignOutStaffHandler signOutStaffHandler) : ControllerBase
{
    /// <summary>Signs a member of the team in.</summary>
    [HttpPost(Name = "SignInStaff")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.StaffSignIn)]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: sign in with email address, password and authenticator code.")]
    [EndpointDescription("Returns a bearer for the staff routes. It ends after 30 minutes without a request and after 8 hours at the latest. A wrong address, password or code gives the same 401 invalid_credentials, and a code works once. Attempts are limited to 20 per network address and 10 per email address in 15 minutes, right or wrong; a limited attempt returns 429 rate_limited with Retry-After. The dashboard keeps the bearer in a cookie that scripts cannot read.")]
    [ProducesResponseType<SignInStaffResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SignInStaffAsync(SignInStaffRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new SignInStaffCommand(request.Email, request.Password, request.Code,
            StaffProblems.ClientAddress(this));
        return await signInStaffHandler.HandleAsync(command, cancellationToken) switch
        {
            SignInStaffResult.SignedIn signedIn => Ok(new SignInStaffResponse(signedIn.Token, signedIn.ExpiresAt)),
            SignInStaffResult.InvalidCredentials =>
                DiscoveryProblems.Coded(this, StatusCodes.Status401Unauthorized, "invalid_credentials"),
            SignInStaffResult.Limited limited => DiscoveryProblems.LimitReached(this, limited.RetryAfter),
            _ => throw new InvalidOperationException("Unexpected staff sign-in outcome.")
        };
    }

    /// <summary>Tells who is signed in.</summary>
    [HttpGet("current", Name = "GetCurrentStaff")]
    [Authorize(Policy = Policies.WorkAsStaff)]
    [EnableRateLimiting(RateLimits.Staff)]
    [EndpointSummary("Staff: who is signed in, with their role.")]
    [EndpointDescription("The role decides what the dashboard shows. Every route checks it again. confirmedUntil tells until when sensitive actions work without a new authenticator code.")]
    [ProducesResponseType<CurrentStaffResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> GetCurrentStaffAsync(CancellationToken cancellationToken) =>
        await getCurrentStaffHandler.HandleAsync(cancellationToken) switch
        {
            GetCurrentStaffResult.Found found =>
                Ok(new CurrentStaffResponse(StaffMemberResponse.From(found.Member), found.ConfirmedUntil)),
            GetCurrentStaffResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected current staff outcome.")
        };

    /// <summary>Confirms with a new authenticator code that the right person is still at the browser.</summary>
    [HttpPost("current/confirmation", Name = "ConfirmStaffIdentity")]
    [Authorize(Policy = Policies.WorkAsStaff)]
    [EnableRateLimiting(RateLimits.Staff)]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Staff: enter a new authenticator code before a sensitive action.")]
    [EndpointDescription("Sensitive actions answer 403 confirmation_required when the last code is older than 10 minutes. A right code allows them for 10 minutes. A wrong or already used code returns 400 invalid_code, and after 5 of them in 15 minutes 429 rate_limited with Retry-After. The session itself does not get longer.")]
    [ProducesResponseType<ConfirmStaffIdentityResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> ConfirmStaffIdentityAsync(ConfirmStaffIdentityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await confirmStaffIdentityHandler.HandleAsync(request.Code, cancellationToken) switch
        {
            ConfirmStaffIdentityResult.Confirmed confirmed => Ok(new ConfirmStaffIdentityResponse(confirmed.Until)),
            ConfirmStaffIdentityResult.WrongCode =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_code"),
            ConfirmStaffIdentityResult.Limited limited => DiscoveryProblems.LimitReached(this, limited.RetryAfter),
            ConfirmStaffIdentityResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected confirmation outcome.")
        };
    }

    /// <summary>Signs the calling browser out.</summary>
    [HttpDelete("current", Name = "SignOutStaff")]
    [Authorize(Policy = Policies.WorkAsStaff)]
    [EnableRateLimiting(RateLimits.Staff)]
    [EndpointSummary("Staff: sign out.")]
    [EndpointDescription("The bearer stops working at once.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> SignOutStaffAsync(CancellationToken cancellationToken) =>
        await signOutStaffHandler.HandleAsync(cancellationToken) ? NoContent() : Forbid(StaffAuthentication.SchemeName);
}
