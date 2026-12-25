using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;

namespace WeCan.Domain.Features.Moderation;

/// <summary>Times, limits and codes of the work of staff.</summary>
public static class ModerationRules
{
    /// <summary>Checks and ordinary reports are handled within this time, every day (decision C22).</summary>
    public static readonly TimeSpan HandledWithin = TimeSpan.FromHours(24);

    /// <summary>A person looks at an urgent report within this time (decision C43).</summary>
    public static readonly TimeSpan UrgentSeenWithin = TimeSpan.FromHours(1);

    /// <summary>Managers are told again when nobody has opened a critical case after this time.</summary>
    public static readonly TimeSpan CriticalReminderAfter = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Managers are told when nobody has opened an urgent case after this time, while the hour is not over yet.
    /// </summary>
    public static readonly TimeSpan UrgentReminderAfter = TimeSpan.FromMinutes(45);

    /// <summary>The longest suspension, in days. Anything longer is a ban, which only a manager decides (C37).</summary>
    public const int MaxSuspensionDays = 90;

    /// <summary>The most items of the waiting list that one request returns.</summary>
    public const int QueueShown = 50;

    /// <summary>The most reports of one case that staff see. The count tells how many there are.</summary>
    public const int ReportsShown = 50;

    /// <summary>The most past actions and cases that the view of an account shows.</summary>
    public const int HistoryShown = 50;

    /// <summary>The most members that staff see when they look for a new owner.</summary>
    public const int CandidatesShown = 50;

    /// <summary>
    /// How many months the note and the copied text of a report are kept after its case is closed (requirements
    /// section 19).
    /// </summary>
    public const int CopyKeptForMonths = 12;

    /// <summary>
    /// The broken rule with this code, or null. The rules a person can break are the reasons for reports, except wrong
    /// details of a place, and self-harm, for which nobody is punished.
    /// </summary>
    public static ReportReason? Rule(string? code) =>
        ReportCodes.ParseReason(code) is { } reason and not (ReportReason.IncorrectPlaceData or ReportReason.SelfHarm)
            ? reason : null;

    /// <summary>Until when somebody should have handled an item, or looked at an urgent one.</summary>
    /// <param name="since">Since when it waits.</param>
    /// <param name="urgentSince">Since when it is urgent, or null.</param>
    public static DateTimeOffset DueAt(DateTimeOffset since, DateTimeOffset? urgentSince) =>
        urgentSince is { } urgent ? urgent + UrgentSeenWithin : since + HandledWithin;

    /// <summary>The stable code of a case outcome.</summary>
    public static string Code(ReportCaseOutcome outcome) => outcome switch
    {
        ReportCaseOutcome.NoAction => "no_action",
        ReportCaseOutcome.ContentRemoved => "content_removed",
        ReportCaseOutcome.AccountAction => "account_action",
        ReportCaseOutcome.PlaceChanged => "place_changed",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown case outcome.")
    };

    /// <summary>The stable code of a restriction.</summary>
    public static string Code(RestrictionKind kind) => kind switch
    {
        RestrictionKind.Suspension => "suspension",
        RestrictionKind.Ban => "ban",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown restriction.")
    };

    /// <summary>The stable code of a notice.</summary>
    public static string Code(AccountNoticeKind kind) => kind switch
    {
        AccountNoticeKind.Warning => "warning",
        AccountNoticeKind.ContentRemoved => "content_removed",
        AccountNoticeKind.NewDisplayNameRequired => "new_display_name_required",
        AccountNoticeKind.NewUsernameRequired => "new_username_required",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown notice.")
    };

    /// <summary>The stable code of something that waits.</summary>
    public static string Code(QueueItemKind kind) => kind switch
    {
        QueueItemKind.ReportCase => "report_case",
        QueueItemKind.Photo => "photo",
        QueueItemKind.ContentCheck => "content_check",
        QueueItemKind.OwnerlessCommunity => "ownerless_community",
        QueueItemKind.Place => "place",
        QueueItemKind.Appeal => "appeal",
        QueueItemKind.SignUpReview => "sign_up_review",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown queue item.")
    };

    /// <summary>The stable code of an account's state, for staff only.</summary>
    public static string Code(AccountStatus status) => status switch
    {
        AccountStatus.Active => "active",
        AccountStatus.Suspended => "suspended",
        AccountStatus.Deactivated => "deactivated",
        AccountStatus.PendingDeletion => "pending_deletion",
        AccountStatus.Deleted => "deleted",
        AccountStatus.Banned => "banned",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown account status.")
    };
}
