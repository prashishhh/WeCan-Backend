using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.InviteStaff;

/// <summary>Invites a member of the team by email. There is no other way in: nobody registers for the dashboard.</summary>
public sealed class InviteStaffHandler(ICurrentStaff caller, IStaffAccounts accounts, StaffInvitationIssuer issuer,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<InviteStaffResult> HandleAsync(InviteStaffCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { IsManager: true } access)
        {
            return new InviteStaffResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        if (!StaffRules.IsConfirmed(access.ConfirmedAt, now))
        {
            return new InviteStaffResult.ConfirmationRequired();
        }

        if (EmailDestination.TryCreate(command.Email) is not { } email)
        {
            return new InviteStaffResult.Invalid("email");
        }

        if (StaffName.TryCreate(command.Name) is not { } name)
        {
            return new InviteStaffResult.Invalid("name");
        }

        if (StaffRules.Role(command.Role) is not { } role)
        {
            return new InviteStaffResult.Invalid("role");
        }

        var username = Username.TryCreate(command.Username);
        if (username is null && (command.Username is not null || !command.HasNoAccount))
        {
            return new InviteStaffResult.Invalid("username");
        }

        if (username is not null && command.HasNoAccount)
        {
            return new InviteStaffResult.Invalid("hasNoAccount");
        }

        if (ActionReason.TryCreate(command.Reason) is not { } reason)
        {
            return new InviteStaffResult.Invalid("reason");
        }

        var (token, verifier) = issuer.Create();
        return await accounts.InviteAsync(new NewStaffMember(email, name, role, username, verifier),
            new StaffChange(access.StaffId, reason, now), cancellationToken) switch
        {
            StaffInvitationOutcome.Invited invited =>
                new InviteStaffResult.Invited(invited.Member, await issuer.SendAsync(invited.Member.Email, token)),
            StaffInvitationOutcome.AlreadyStaff => new InviteStaffResult.AlreadyStaff(),
            StaffInvitationOutcome.UnknownUsername => new InviteStaffResult.Invalid("username"),
            StaffInvitationOutcome.NotAllowed => new InviteStaffResult.Forbidden(),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }
}
