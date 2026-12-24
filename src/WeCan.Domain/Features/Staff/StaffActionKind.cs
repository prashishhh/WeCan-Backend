namespace WeCan.Domain.Features.Staff;

/// <summary>What a staff action did. The numbers are stored and never reused.</summary>
public enum StaffActionKind : short
{
    /// <summary>A manager invited a new member of the team, or the first manager was created on the server.</summary>
    Invited = 1,

    /// <summary>A member of the team must set up sign-in again, after a lost phone or password.</summary>
    SignInReset = 2,

    /// <summary>A manager closed a staff account.</summary>
    Closed = 3,

    /// <summary>The invited person set a password and an authenticator app.</summary>
    SetUp = 4,

    /// <summary>A member of the team signed in.</summary>
    SignedIn = 5
}
