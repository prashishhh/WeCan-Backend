using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Staff.AcceptStaffInvitation;
using WeCan.Api.Features.Staff.OpenStaffInvitation;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Staff.AcceptStaffInvitation;
using WeCan.Application.Features.Staff.OpenStaffInvitation;

namespace WeCan.Api.Features.Staff;

/// <summary>Setting up a staff account from an invitation link, before any sign-in is possible.</summary>
/// <remarks>The secret of the link travels in the body and never in an address, so it stays out of access logs.</remarks>
[ApiController]
[Route("api/v1/staff/invitations")]
[RequiresTokenServer]
[AllowAnonymous]
[EnableRateLimiting(RateLimits.StaffSignIn)]
[Consumes("application/json")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class StaffInvitationsController(OpenStaffInvitationHandler openStaffInvitationHandler,
    AcceptStaffInvitationHandler acceptStaffInvitationHandler) : ControllerBase
{
    private const string InvalidInvitation = "invalid_or_expired_invitation";

    /// <summary>Shows the invited person what to set up.</summary>
    [HttpPost("open", Name = "OpenStaffInvitation")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Staff: open an invitation and get the secret for the authenticator app.")]
    [EndpointDescription("Opening it again shows the same secret, so a scanned code keeps working. An unknown, used or expired invitation returns 400 invalid_or_expired_invitation: a manager sends a new one. An invitation works for 48 hours. Opening and using invitations is limited to 20 requests per network address in 15 minutes.")]
    [ProducesResponseType<OpenStaffInvitationResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> OpenStaffInvitationAsync(OpenStaffInvitationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await openStaffInvitationHandler.HandleAsync(request.Token, StaffProblems.ClientAddress(this),
            cancellationToken) switch
        {
            OpenStaffInvitationResult.Opened opened => Ok(new OpenStaffInvitationResponse(opened.Name, opened.Email,
                opened.Role, opened.AuthenticatorAddress, opened.AuthenticatorSecret, opened.ExpiresAt)),
            OpenStaffInvitationResult.Invalid => Coded(InvalidInvitation),
            OpenStaffInvitationResult.Limited limited => DiscoveryProblems.LimitReached(this, limited.RetryAfter),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }

    /// <summary>Sets the password and the authenticator app.</summary>
    [HttpPost("accept", Name = "AcceptStaffInvitation")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: use an invitation by choosing a password and entering the first authenticator code.")]
    [EndpointDescription("The password follows the rules of the app: 15 to 128 characters and not a common or leaked one (400 password_too_short, password_too_long or password_blocked). A wrong code returns 400 invalid_code. After either error the invitation keeps working. On success it is used up and nobody is signed in: the person signs in next with a new code. An invitation that was never opened, or is unknown, used or expired, returns 400 invalid_or_expired_invitation.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AcceptStaffInvitationAsync(AcceptStaffInvitationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await acceptStaffInvitationHandler.HandleAsync(request.Token, request.Password, request.Code,
            StaffProblems.ClientAddress(this), cancellationToken) switch
        {
            AcceptStaffInvitationResult.Accepted => NoContent(),
            AcceptStaffInvitationResult.Invalid => Coded(InvalidInvitation),
            AcceptStaffInvitationResult.WrongCode => Coded("invalid_code"),
            AcceptStaffInvitationResult.PasswordRefused refused => Coded(refused.Problem switch
            {
                PasswordProblem.TooShort => "password_too_short",
                PasswordProblem.TooLong => "password_too_long",
                PasswordProblem.Blocked => "password_blocked",
                _ => "invalid_input"
            }),
            AcceptStaffInvitationResult.Limited limited => DiscoveryProblems.LimitReached(this, limited.RetryAfter),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }

    private ObjectResult Coded(string code) => DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, code);
}
