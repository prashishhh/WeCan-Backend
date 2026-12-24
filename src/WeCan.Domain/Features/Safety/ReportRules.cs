namespace WeCan.Domain.Features.Safety;

/// <summary>Limits of reports.</summary>
public static class ReportRules
{
    /// <summary>The most reports one person can send within <see cref="Window"/>.</summary>
    public const int PerWindow = 10;

    /// <summary>The time a report counts towards the limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>Whether something of this kind can be reported for this reason.</summary>
    public static bool Fits(ReportTarget target, ReportReason reason) => target switch
    {
        ReportTarget.Profile or ReportTarget.ConnectionRequest or ReportTarget.Message
            or ReportTarget.Photo or ReportTarget.NowSession or ReportTarget.NowInvitation or ReportTarget.Activity
            or ReportTarget.Community or ReportTarget.CommunityPost or ReportTarget.CommunityReply
            or ReportTarget.Event or ReportTarget.Opportunity or ReportTarget.OpportunityApplication =>
            reason is not ReportReason.IncorrectPlaceData,
        ReportTarget.Place => reason is not (ReportReason.Harassment or ReportReason.Impersonation),
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unknown report target.")
    };
}
