using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.DismissReportCase;

/// <summary>Closes a report case because nothing broke a rule. The reporters learn that it was reviewed.</summary>
public sealed class DismissReportCaseHandler(ICurrentStaff caller, IReportCases cases, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="caseId">The case.</param>
    /// <param name="seenReports">How many reports the case had on the caller's screen.</param>
    /// <param name="reason">Why, for the team only.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid caseId, int seenReports, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        if (seenReports < 1)
        {
            return new DecisionResult.Invalid("reportCount");
        }

        return StaffDecision.TryCreate(access, reason, clock.GetUtcNow()) is { } decision
            ? DecisionResult.From(await cases.DismissAsync(caseId, seenReports, decision, cancellationToken))
            : new DecisionResult.Invalid("reason");
    }
}
