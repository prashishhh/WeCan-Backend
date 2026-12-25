using WeCan.Application.Features.Staff.Accounts;

namespace WeCan.Application.Features.Staff.ResetStaffSignIn;

/// <summary>The outcome of resetting a sign-in. Contains no HTTP types.</summary>
public abstract record ResetStaffSignInResult
{
    private ResetStaffSignInResult() { }

    /// <summary>The account waits for its new invitation.</summary>
    public sealed record Reset(StaffMember Member, bool EmailSent) : ResetStaffSignInResult;

    /// <summary>A field is missing or not usable.</summary>
    public sealed record Invalid(string Field) : ResetStaffSignInResult;

    /// <summary>There is no such open account.</summary>
    public sealed record NotFound : ResetStaffSignInResult;

    /// <summary>The last code from the authenticator app is too old for this.</summary>
    public sealed record ConfirmationRequired : ResetStaffSignInResult;

    /// <summary>The caller is not a manager.</summary>
    public sealed record Forbidden : ResetStaffSignInResult;
}
