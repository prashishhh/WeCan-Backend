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
    SignedIn = 5,

    /// <summary>The reports about a record were closed without an action.</summary>
    ReportDismissed = 6,

    /// <summary>The reported content was removed.</summary>
    ContentRemoved = 7,

    /// <summary>A person was warned.</summary>
    Warned = 8,

    /// <summary>An account was suspended until a date.</summary>
    Suspended = 9,

    /// <summary>A manager banned an account.</summary>
    Banned = 10,

    /// <summary>A suspension ended early, or a ban was taken back.</summary>
    RestrictionLifted = 11,

    /// <summary>A word was added to the banned word list.</summary>
    BannedWordAdded = 12,

    /// <summary>A word was taken off the banned word list.</summary>
    BannedWordRemoved = 13,

    /// <summary>A photo passed its check.</summary>
    PhotoApproved = 14,

    /// <summary>A photo did not pass its check.</summary>
    PhotoRefused = 15,

    /// <summary>A photo was removed after it had been approved.</summary>
    PhotoRemoved = 16,

    /// <summary>Content passed its check and is open to others.</summary>
    ContentApproved = 17,

    /// <summary>Content did not pass its check. The reason is what its owner was told.</summary>
    ContentRefused = 18,

    /// <summary>A member became the owner of a community that had none.</summary>
    CommunityOwnerNamed = 19,

    /// <summary>A place was added.</summary>
    PlaceAdded = 20,

    /// <summary>What a place says was changed.</summary>
    PlaceCorrected = 21,

    /// <summary>A place was put on the list.</summary>
    PlaceListed = 22,

    /// <summary>A place was taken off the list.</summary>
    PlaceHidden = 23,

    /// <summary>A place was looked at and left as it is.</summary>
    PlaceChecked = 24,

    /// <summary>A report case was opened and its evidence read.</summary>
    CaseOpened = 25,

    /// <summary>An account was opened with its history.</summary>
    AccountOpened = 26,

    /// <summary>A person has to choose a new display name.</summary>
    DisplayNameRefused = 27,

    /// <summary>A person has to choose a new username.</summary>
    UsernameRefused = 28,

    /// <summary>An appeal was accepted, and the suspension or ban ended.</summary>
    AppealAccepted = 29,

    /// <summary>An appeal was refused, and the suspension or ban stays.</summary>
    AppealRefused = 30,

    /// <summary>A contact of a banned person belongs to somebody else now.</summary>
    BanMatchCleared = 31,

    /// <summary>A match with a banned person stays.</summary>
    BanMatchKept = 32,

    /// <summary>A manager opened a feature for everybody.</summary>
    FeatureOpened = 33,

    /// <summary>A manager closed a feature for everybody.</summary>
    FeatureClosed = 34,

    /// <summary>A place got a cover, or another one.</summary>
    PlaceCoverSet = 35,

    /// <summary>The cover of a place was taken away.</summary>
    PlaceCoverRemoved = 36
}
