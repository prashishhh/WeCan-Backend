using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Moderation.ReportCases;

/// <summary>Report cases, on the moderation role. A decision closes every report of the case.</summary>
public interface IReportCases
{
    /// <summary>
    /// Opens one case with its reports and records who opened it. Null when it does not exist or this person may not
    /// decide about it.
    /// </summary>
    Task<ReportCase?> OpenAsync(StaffAccess by, Guid caseId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Closes an open case without an action.</summary>
    /// <param name="caseId">The case.</param>
    /// <param name="seenReports">How many reports the decider has seen. A case with more stays open.</param>
    /// <param name="decision">Who decides and why.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    Task<DecisionOutcome> DismissAsync(Guid caseId, int seenReports, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Removes what the case is about, tells the person and closes the case.</summary>
    Task<DecisionOutcome> RemoveContentAsync(Guid caseId, ReportReason rule, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Empties the notes and copied texts of reports whose case was closed before a time.</summary>
    Task<int> RemoveCopiesAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken);
}
