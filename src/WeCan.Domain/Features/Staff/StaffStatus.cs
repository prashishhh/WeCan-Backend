namespace WeCan.Domain.Features.Staff;

/// <summary>The state of a staff account.</summary>
public enum StaffStatus : short
{
    /// <summary>Invited, or asked to set up sign-in again. No sign-in works until the invitation is used.</summary>
    Invited = 1,

    /// <summary>Has a password and an authenticator app, and can sign in.</summary>
    Active = 2,

    /// <summary>Closed for good. It is kept because the staff actions of the past name it.</summary>
    Closed = 3
}
