namespace WeCan.Domain.Features.Safety;

/// <summary>Limits of reports.</summary>
public static class ReportRules
{
    /// <summary>The most reports for ordinary reasons that one person can send within <see cref="Window"/>.</summary>
    public const int PerWindow = 10;

    /// <summary>
    /// The most urgent reports within <see cref="Window"/>. They have a limit of their own, so that somebody who already
    /// sent many ordinary reports, or is attacked by a group, can still call for help.
    /// </summary>
    public const int UrgentPerWindow = 30;

    /// <summary>The time a report counts towards the limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>
    /// Whether a person looks at such a report within an hour (decision C43). <c>wecan.join_report_case</c> repeats this
    /// rule and the next one.
    /// </summary>
    public static bool IsUrgent(ReportReason reason) => IsCritical(reason)
        || reason is ReportReason.Harassment or ReportReason.UnsafeActivity or ReportReason.UnderAge;

    /// <summary>Whether somebody may be in danger now, so that managers are told at once.</summary>
    public static bool IsCritical(ReportReason reason) =>
        reason is ReportReason.SelfHarm or ReportReason.ChildAbuse or ReportReason.Threat;

    /// <summary>Whether something of this kind can be reported for this reason.</summary>
    public static bool Fits(ReportTarget target, ReportReason reason) => target switch
    {
        ReportTarget.Profile or ReportTarget.ConnectionRequest or ReportTarget.Message
            or ReportTarget.Photo or ReportTarget.NowSession or ReportTarget.NowInvitation or ReportTarget.Activity
            or ReportTarget.Community or ReportTarget.CommunityPost or ReportTarget.CommunityReply
            or ReportTarget.Event or ReportTarget.Opportunity or ReportTarget.OpportunityApplication =>
            reason is not ReportReason.IncorrectPlaceData,
        ReportTarget.Place => reason is ReportReason.Scam or ReportReason.UnsafeActivity
            or ReportReason.ObjectionableContent or ReportReason.IncorrectPlaceData,
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unknown report target.")
    };
}
