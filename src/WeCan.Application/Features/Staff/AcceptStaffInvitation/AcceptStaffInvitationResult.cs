using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Application.Features.Staff.AcceptStaffInvitation;

/// <summary>The outcome of using an invitation. Contains no HTTP types.</summary>
public abstract record AcceptStaffInvitationResult
{
    private AcceptStaffInvitationResult() { }

    /// <summary>The account is ready. The person signs in next.</summary>
    public sealed record Accepted : AcceptStaffInvitationResult;

    /// <summary>The invitation is unknown, used, expired or was never opened.</summary>
    public sealed record Invalid : AcceptStaffInvitationResult;

    /// <summary>The code does not come from the shown secret. The invitation keeps working.</summary>
    public sealed record WrongCode : AcceptStaffInvitationResult;

    /// <summary>The password breaks a rule. The invitation keeps working.</summary>
    public sealed record PasswordRefused(PasswordProblem Problem) : AcceptStaffInvitationResult;

    /// <summary>Too many attempts from this network.</summary>
    public sealed record Limited(TimeSpan RetryAfter) : AcceptStaffInvitationResult;
}
