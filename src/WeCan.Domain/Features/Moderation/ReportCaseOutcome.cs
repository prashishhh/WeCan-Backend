namespace WeCan.Domain.Features.Moderation;

/// <summary>How a report case ended. Values match <c>report_cases.outcome</c> and are never renumbered.</summary>
public enum ReportCaseOutcome : short
{
    /// <summary>Nothing broke a rule.</summary>
    NoAction = 1,

    /// <summary>The reported content was removed.</summary>
    ContentRemoved = 2,

    /// <summary>The person was warned, suspended or banned.</summary>
    AccountAction = 3,

    /// <summary>The reported place was corrected or hidden.</summary>
    PlaceChanged = 4
}
