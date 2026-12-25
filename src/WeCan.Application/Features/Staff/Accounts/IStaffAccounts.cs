using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.Accounts;

/// <summary>The staff accounts, on the staff role.</summary>
/// <remarks>
/// Changes to staff accounts take turns, and each one checks again that the acting manager is still active. Two
/// managers who close each other at the same moment therefore cannot leave the team without one.
/// </remarks>
public interface IStaffAccounts
{
    /// <summary>One account, or null.</summary>
    Task<StaffMember?> FindAsync(Guid staffId, CancellationToken cancellationToken);

    /// <summary>Every account: the open ones first, then the closed ones, each by name.</summary>
    Task<IReadOnlyList<StaffMember>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds an account with an invitation and records who invited it.</summary>
    Task<StaffInvitationOutcome> InviteAsync(NewStaffMember member, StaffChange change,
        CancellationToken cancellationToken);

    /// <summary>
    /// Creates the first manager, or gives the only manager a new invitation. Runs from the server command alone.
    /// </summary>
    /// <param name="email">The address that signs in.</param>
    /// <param name="name">The person's name.</param>
    /// <param name="username">Their own WeCan account, or null when they have none. A new invitation keeps what is stored.</param>
    /// <param name="invitationVerifier">The keyed verifier of the invitation secret.</param>
    /// <param name="now">The time of the invitation.</param>
    /// <param name="cancellationToken">Cancels the change before it is saved.</param>
    Task<FirstManagerOutcome> CreateManagerAsync(EmailDestination email, StaffName name, Username? username,
        byte[] invitationVerifier, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the password and the authenticator app of an open account, ends its sessions and gives it a new
    /// invitation.
    /// </summary>
    Task<StaffChangeOutcome> ResetAsync(Guid staffId, byte[] invitationVerifier, StaffChange change,
        CancellationToken cancellationToken);

    /// <summary>Closes an open account for good and ends its sessions and its invitation.</summary>
    Task<StaffChangeOutcome> CloseAsync(Guid staffId, StaffChange change, CancellationToken cancellationToken);
}

/// <summary>A person to invite.</summary>
/// <param name="Email">The address that gets the invitation.</param>
/// <param name="Name">The person's name.</param>
/// <param name="Role">What they may do.</param>
/// <param name="Username">Their own WeCan account, or null when they said that they have none.</param>
/// <param name="InvitationVerifier">The keyed verifier of the invitation secret.</param>
public sealed record NewStaffMember(EmailDestination Email, StaffName Name, StaffRole Role, Username? Username,
    byte[] InvitationVerifier);

/// <summary>Who changes a staff account, why and when.</summary>
/// <param name="ManagerId">The manager.</param>
/// <param name="Reason">Why.</param>
/// <param name="At">When.</param>
public sealed record StaffChange(Guid ManagerId, ActionReason Reason, DateTimeOffset At);

/// <summary>What inviting did.</summary>
public abstract record StaffInvitationOutcome
{
    private StaffInvitationOutcome() { }

    /// <summary>The account exists and waits for its invitation to be used.</summary>
    public sealed record Invited(StaffMember Member) : StaffInvitationOutcome;

    /// <summary>An open staff account has this address or this WeCan account.</summary>
    public sealed record AlreadyStaff : StaffInvitationOutcome;

    /// <summary>No WeCan account has the username.</summary>
    public sealed record UnknownUsername : StaffInvitationOutcome;

    /// <summary>The acting manager is not active any more.</summary>
    public sealed record NotAllowed : StaffInvitationOutcome;
}

/// <summary>What the server command did.</summary>
public enum FirstManagerOutcome
{
    /// <summary>A new manager account waits for its invitation.</summary>
    Created = 1,

    /// <summary>The manager with this address must set up sign-in again.</summary>
    Reset = 2,

    /// <summary>Another manager can sign in and does this in the dashboard.</summary>
    ManagerExists = 3,

    /// <summary>An open account that is not a manager has this address, or any has this WeCan account.</summary>
    AlreadyStaff = 4,

    /// <summary>No WeCan account has the username.</summary>
    UnknownUsername = 5
}

/// <summary>What changing an account did.</summary>
public abstract record StaffChangeOutcome
{
    private StaffChangeOutcome() { }

    /// <summary>The change is made.</summary>
    public sealed record Changed(StaffMember Member) : StaffChangeOutcome;

    /// <summary>There is no such open account.</summary>
    public sealed record NotFound : StaffChangeOutcome;

    /// <summary>The acting manager is not active any more.</summary>
    public sealed record NotAllowed : StaffChangeOutcome;
}
