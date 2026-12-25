using WeCan.Application.Features.Staff.Accounts;

namespace WeCan.Application.Features.Staff.InviteStaff;

/// <summary>The outcome of an invitation. Contains no HTTP types.</summary>
public abstract record InviteStaffResult
{
    private InviteStaffResult() { }

    /// <summary>The account waits for its invitation. When the email was not sent, a manager resets the sign-in.</summary>
    public sealed record Invited(StaffMember Member, bool EmailSent) : InviteStaffResult;

    /// <summary>A field is missing or not usable.</summary>
    public sealed record Invalid(string Field) : InviteStaffResult;

    /// <summary>An open staff account has this address or this WeCan account.</summary>
    public sealed record AlreadyStaff : InviteStaffResult;

    /// <summary>The last code from the authenticator app is too old for this.</summary>
    public sealed record ConfirmationRequired : InviteStaffResult;

    /// <summary>The caller is not a manager.</summary>
    public sealed record Forbidden : InviteStaffResult;
}
