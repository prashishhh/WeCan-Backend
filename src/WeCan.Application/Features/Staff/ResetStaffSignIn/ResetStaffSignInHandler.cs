using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.ResetStaffSignIn;

/// <summary>
/// Gives a member of the team a new invitation after a lost phone, a forgotten password or an invitation that never
/// arrived.
/// </summary>
/// <remarks>
/// A manager does this after making sure who asks. There is no forgot-password page for the dashboard, because an email
/// inbox alone must never open a staff account. The old password, authenticator app and sessions stop working at once.
/// </remarks>
public sealed class ResetStaffSignInHandler(ICurrentStaff caller, IStaffAccounts accounts, StaffInvitationIssuer issuer,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<ResetStaffSignInResult> HandleAsync(Guid staffId, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { IsManager: true } access)
        {
            return new ResetStaffSignInResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        if (!StaffRules.IsConfirmed(access.ConfirmedAt, now))
        {
            return new ResetStaffSignInResult.ConfirmationRequired();
        }

        if (ActionReason.TryCreate(reason) is not { } why)
        {
            return new ResetStaffSignInResult.Invalid("reason");
        }

        var (token, verifier) = issuer.Create();
        return await accounts.ResetAsync(staffId, verifier, new StaffChange(access.StaffId, why, now),
            cancellationToken) switch
        {
            StaffChangeOutcome.Changed changed =>
                new ResetStaffSignInResult.Reset(changed.Member, await issuer.SendAsync(changed.Member.Email, token)),
            StaffChangeOutcome.NotFound => new ResetStaffSignInResult.NotFound(),
            StaffChangeOutcome.NotAllowed => new ResetStaffSignInResult.Forbidden(),
            _ => throw new InvalidOperationException("Unexpected reset outcome.")
        };
    }
}
