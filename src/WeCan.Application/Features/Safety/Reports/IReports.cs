using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Safety.Reports;

/// <summary>Records reports for staff, each with a copy of the reported text as it was at that moment.</summary>
public interface IReports
{
    /// <summary>
    /// Records a report. While an earlier report of the same thing by the same person is open, that one is returned and
    /// nothing is added. The checks, the copy and the record share one transaction.
    /// </summary>
    Task<ReportFiling> FileAsync(NewReport report, CancellationToken cancellationToken);
}

/// <summary>A checked report.</summary>
/// <param name="ReporterId">The account that reports.</param>
/// <param name="Target">The kind of thing reported.</param>
/// <param name="TargetId">Its identifier. A profile is named by its account.</param>
/// <param name="Reason">Why it is reported.</param>
/// <param name="Note">The reporting person's own words, or null.</param>
/// <param name="At">When the report was sent.</param>
public sealed record NewReport(Guid ReporterId, ReportTarget Target, Guid TargetId, ReportReason Reason,
    ReportNote? Note, DateTimeOffset At);

/// <summary>The outcome of recording a report in the database.</summary>
public abstract record ReportFiling
{
    private ReportFiling() { }

    /// <summary>The report is recorded, now or earlier.</summary>
    public sealed record Filed(Guid ReportId) : ReportFiling;

    /// <summary>The reported thing does not exist. Nothing was recorded.</summary>
    public sealed record NotFound : ReportFiling;

    /// <summary>The person sent too many reports. Nothing was recorded.</summary>
    /// <param name="RetryAfter">How long until another report is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : ReportFiling;

    /// <summary>The account may not use Discovery. Nothing was recorded.</summary>
    public sealed record NotEligible : ReportFiling;
}
