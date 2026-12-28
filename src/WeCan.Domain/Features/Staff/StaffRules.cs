using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Login;

namespace WeCan.Domain.Features.Staff;

/// <summary>Times, limits and codes of staff accounts.</summary>
/// <remarks>
/// Staff can read reports and act on accounts, so their sessions are much shorter than those of the app: a browser left
/// open is signed out after half an hour, and no session outlives a working day.
/// </remarks>
public static class StaffRules
{
    /// <summary>How long an invitation link works.</summary>
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromHours(48);

    /// <summary>The longest session, however busy it is.</summary>
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);

    /// <summary>A session ends after this long without a request.</summary>
    public static readonly TimeSpan IdleLifetime = TimeSpan.FromMinutes(30);

    /// <summary>
    /// How long a code from the authenticator app allows sensitive actions, such as inviting staff. Signing in counts.
    /// </summary>
    public static readonly TimeSpan ConfirmedFor = TimeSpan.FromMinutes(10);

    /// <summary>How long ended sessions and used invitations are kept before they are removed.</summary>
    public static readonly TimeSpan EndedKeptFor = TimeSpan.FromDays(30);

    /// <summary>Length of every attempt window, the same as for the app's sign-in.</summary>
    public static readonly TimeSpan AttemptWindow = LoginLimits.Window;

    /// <summary>Sign-in attempts for one email address in one window, whether or not it has a staff account.</summary>
    public const int AttemptsPerEmail = LoginLimits.AttemptsPerEmail;

    /// <summary>Sign-in attempts and used invitation links from one network address in one window.</summary>
    public const int AttemptsPerAddress = LoginLimits.AttemptsPerAddress;

    /// <summary>Codes that one session may try in one window when it confirms a sensitive action.</summary>
    public const int ConfirmationsPerSession = 5;

    /// <summary>Whether a session confirmed at <paramref name="confirmedAt"/> may still do something sensitive.</summary>
    public static bool IsConfirmed(DateTimeOffset confirmedAt, DateTimeOffset now) => confirmedAt > now - ConfirmedFor;

    /// <summary>The stable code of a role.</summary>
    public static string Code(StaffRole role) => role switch
    {
        StaffRole.Staff => "staff",
        StaffRole.Manager => "manager",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown staff role.")
    };

    /// <summary>The role with this code, or null.</summary>
    public static StaffRole? Role(string? code) => code switch
    {
        "staff" => StaffRole.Staff,
        "manager" => StaffRole.Manager,
        _ => null
    };

    /// <summary>The stable code of a state.</summary>
    public static string Code(StaffStatus status) => status switch
    {
        StaffStatus.Invited => "invited",
        StaffStatus.Active => "active",
        StaffStatus.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown staff status.")
    };

    /// <summary>The stable code of a recorded action.</summary>
    public static string Code(StaffActionKind kind) => kind switch
    {
        StaffActionKind.Invited => "staff_invited",
        StaffActionKind.SignInReset => "staff_sign_in_reset",
        StaffActionKind.Closed => "staff_account_closed",
        StaffActionKind.SetUp => "staff_set_up",
        StaffActionKind.SignedIn => "staff_signed_in",
        StaffActionKind.ReportDismissed => "report_dismissed",
        StaffActionKind.ContentRemoved => "content_removed",
        StaffActionKind.Warned => "account_warned",
        StaffActionKind.Suspended => "account_suspended",
        StaffActionKind.Banned => "account_banned",
        StaffActionKind.RestrictionLifted => "restriction_lifted",
        StaffActionKind.BannedWordAdded => "banned_word_added",
        StaffActionKind.BannedWordRemoved => "banned_word_removed",
        StaffActionKind.PhotoApproved => "photo_approved",
        StaffActionKind.PhotoRefused => "photo_refused",
        StaffActionKind.PhotoRemoved => "photo_removed",
        StaffActionKind.ContentApproved => "content_approved",
        StaffActionKind.ContentRefused => "content_refused",
        StaffActionKind.CommunityOwnerNamed => "community_owner_named",
        StaffActionKind.PlaceAdded => "place_added",
        StaffActionKind.PlaceCorrected => "place_corrected",
        StaffActionKind.PlaceListed => "place_listed",
        StaffActionKind.PlaceHidden => "place_hidden",
        StaffActionKind.PlaceChecked => "place_checked",
        StaffActionKind.CaseOpened => "case_opened",
        StaffActionKind.AccountOpened => "account_opened",
        StaffActionKind.DisplayNameRefused => "display_name_refused",
        StaffActionKind.UsernameRefused => "username_refused",
        StaffActionKind.AppealAccepted => "appeal_accepted",
        StaffActionKind.AppealRefused => "appeal_refused",
        StaffActionKind.BanMatchCleared => "ban_match_cleared",
        StaffActionKind.BanMatchKept => "ban_match_kept",
        StaffActionKind.FeatureOpened => "feature_opened",
        StaffActionKind.FeatureClosed => "feature_closed",
        StaffActionKind.PlaceCoverSet => "place_cover_set",
        StaffActionKind.PlaceCoverRemoved => "place_cover_removed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown staff action.")
    };

    /// <summary>The stable code of what is known about a member's own WeCan account.</summary>
    public static string Code(StaffAppAccount account) => account switch
    {
        StaffAppAccount.Unknown => "unknown",
        StaffAppAccount.Linked => "linked",
        StaffAppAccount.None => "none",
        _ => throw new ArgumentOutOfRangeException(nameof(account), account, "Unknown answer.")
    };

    /// <summary>A new random bearer or invitation secret, in the format of a registration token.</summary>
    public static string GenerateToken() => RegistrationToken.Generate();

    /// <summary>Checks the shape before any database work.</summary>
    public static bool IsWellFormedToken(string? token) => RegistrationToken.IsWellFormed(token);
}
