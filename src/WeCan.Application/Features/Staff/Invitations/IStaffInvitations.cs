using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.Invitations;

/// <summary>The invited person's side of an invitation, on the staff role.</summary>
public interface IStaffInvitations
{
    /// <summary>
    /// Reads an open invitation. The secret for the authenticator app is made on the first call and stays the same, so
    /// loading the page again does not break a code that was already scanned. Returns null for an unknown, used or
    /// expired invitation.
    /// </summary>
    Task<PendingStaffInvitation?> OpenAsync(byte[] tokenVerifier, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Uses the invitation: sets the password and the authenticator app and records it.</summary>
    Task<StaffSetUpOutcome> AcceptAsync(byte[] tokenVerifier, string password, string code, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>An invitation that still works.</summary>
/// <param name="Name">The invited person.</param>
/// <param name="Email">The address they will sign in with.</param>
/// <param name="Role">What they will be allowed to do.</param>
/// <param name="AuthenticatorSecret">The secret to put in the authenticator app. Never logged.</param>
/// <param name="ExpiresAt">When the invitation stops working.</param>
public sealed record PendingStaffInvitation(string Name, string Email, StaffRole Role, byte[] AuthenticatorSecret,
    DateTimeOffset ExpiresAt);

/// <summary>What using an invitation did.</summary>
public abstract record StaffSetUpOutcome
{
    private StaffSetUpOutcome() { }

    /// <summary>The account is ready to sign in.</summary>
    public sealed record Done : StaffSetUpOutcome;

    /// <summary>The invitation is unknown, used, expired or was never opened.</summary>
    public sealed record InvalidInvitation : StaffSetUpOutcome;

    /// <summary>The code does not come from the shown secret.</summary>
    public sealed record WrongCode : StaffSetUpOutcome;

    /// <summary>The password breaks a rule.</summary>
    public sealed record PasswordRefused(PasswordProblem Problem) : StaffSetUpOutcome;
}
