using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Staff.InviteStaff;
using WeCan.Api.Features.Staff.ListStaff;
using WeCan.Application.Features.Staff.CloseStaffAccount;
using WeCan.Application.Features.Staff.InviteStaff;
using WeCan.Application.Features.Staff.ListStaff;
using WeCan.Application.Features.Staff.ResetStaffSignIn;

namespace WeCan.Api.Features.Staff;

/// <summary>The team itself, for managers only.</summary>
/// <remarks>
/// Every change needs a recent authenticator code and a reason, and is recorded with the manager who made it. A role is
/// changed by closing the account and inviting the person again, so the record shows who had which role when.
/// </remarks>
[ApiController]
[Route("api/v1/staff/members")]
[RequiresTokenServer]
[Authorize(Policy = Policies.ManageStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class StaffMembersController(ListStaffHandler listStaffHandler, InviteStaffHandler inviteStaffHandler,
    ResetStaffSignInHandler resetStaffSignInHandler, CloseStaffAccountHandler closeStaffAccountHandler) : ControllerBase
{
    /// <summary>Lists the team.</summary>
    [HttpGet(Name = "ListStaff")]
    [EndpointSummary("Staff, manager only: list the team.")]
    [EndpointDescription("Open accounts by name, then closed ones. Closed accounts stay in the list because the record of staff actions names them.")]
    [ProducesResponseType<StaffListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListStaffAsync(CancellationToken cancellationToken) =>
        await listStaffHandler.HandleAsync(cancellationToken) is { } members
            ? Ok(StaffListResponse.From(members)) : Forbid(StaffAuthentication.SchemeName);

    /// <summary>Invites a member of the team.</summary>
    [HttpPost(Name = "InviteStaff")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff, manager only: invite somebody to the team by email.")]
    [EndpointDescription("Sends a link that works once, for 48 hours. emailSent is false when the email provider did not accept it: reset the sign-in to send another. username links the person's own WeCan account, so that cases about them go to somebody else. For somebody without one, hasNoAccount is true instead: one of the two is always needed. Returns 400 invalid_input with the field, also for a username that does not exist, 409 already_staff when an open staff account has the address or the username, and 403 confirmation_required when the last authenticator code is older than 10 minutes.")]
    [ProducesResponseType<StaffInvitationResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> InviteStaffAsync(InviteStaffRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new InviteStaffCommand(request.Email, request.Name, request.Role, request.Username,
            request.HasNoAccount, request.Reason);
        return await inviteStaffHandler.HandleAsync(command, cancellationToken) switch
        {
            InviteStaffResult.Invited invited => StatusCode(StatusCodes.Status201Created,
                new StaffInvitationResponse(StaffMemberResponse.From(invited.Member), invited.EmailSent)),
            InviteStaffResult.Invalid invalid => StaffProblems.Invalid(this, invalid.Field),
            InviteStaffResult.AlreadyStaff =>
                DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict, "already_staff"),
            InviteStaffResult.ConfirmationRequired => StaffProblems.ConfirmationRequired(this),
            InviteStaffResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }

    /// <summary>Makes a member of the team set up sign-in again.</summary>
    [HttpPost("{staffId:guid}/sign-in-reset", Name = "ResetStaffSignIn")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff, manager only: send a new invitation after a lost phone or a forgotten password.")]
    [EndpointDescription("Make sure who asks before using it. The old password, authenticator app, sessions and invitation stop working at once, and a new link goes to the account's address. Managers can reset their own sign-in. Returns 404 not_found for an unknown or closed account, 400 invalid_input for a missing reason and 403 confirmation_required when the last authenticator code is older than 10 minutes.")]
    [ProducesResponseType<StaffInvitationResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ResetStaffSignInAsync(Guid staffId, StaffReasonRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await resetStaffSignInHandler.HandleAsync(staffId, request.Reason, cancellationToken) switch
        {
            ResetStaffSignInResult.Reset reset =>
                Ok(new StaffInvitationResponse(StaffMemberResponse.From(reset.Member), reset.EmailSent)),
            ResetStaffSignInResult.Invalid invalid => StaffProblems.Invalid(this, invalid.Field),
            ResetStaffSignInResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            ResetStaffSignInResult.ConfirmationRequired => StaffProblems.ConfirmationRequired(this),
            ResetStaffSignInResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected reset outcome.")
        };
    }

    /// <summary>Closes the account of someone who leaves the team.</summary>
    [HttpPost("{staffId:guid}/closure", Name = "CloseStaffAccount")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff, manager only: close a staff account for good.")]
    [EndpointDescription("The person is signed out everywhere at once. Their past actions stay on record. The address can be invited again as a new account. Managers cannot close their own account (409 own_account), so the team always keeps one. Returns 404 not_found for an unknown or closed account, 400 invalid_input for a missing reason and 403 confirmation_required when the last authenticator code is older than 10 minutes.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CloseStaffAccountAsync(Guid staffId, StaffReasonRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await closeStaffAccountHandler.HandleAsync(staffId, request.Reason, cancellationToken) switch
        {
            CloseStaffAccountResult.Closed => NoContent(),
            CloseStaffAccountResult.Invalid invalid => StaffProblems.Invalid(this, invalid.Field),
            CloseStaffAccountResult.Oneself =>
                DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict, "own_account"),
            CloseStaffAccountResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            CloseStaffAccountResult.ConfirmationRequired => StaffProblems.ConfirmationRequired(this),
            CloseStaffAccountResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected closure outcome.")
        };
    }
}
