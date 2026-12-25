using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Moderation.ReportCases;

namespace WeCan.Application.Features.Moderation.GetReportCase;

/// <summary>The outcome of opening a report case. Contains no HTTP types.</summary>
public abstract record GetReportCaseResult
{
    private GetReportCaseResult() { }

    /// <summary>The case with its reports and the photos in them.</summary>
    public sealed record Found(ReportCase Case, IReadOnlyList<ReviewedPhoto> Photos) : GetReportCaseResult;

    /// <summary>There is no such case for this member of the team.</summary>
    public sealed record NotFound : GetReportCaseResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : GetReportCaseResult;
}
