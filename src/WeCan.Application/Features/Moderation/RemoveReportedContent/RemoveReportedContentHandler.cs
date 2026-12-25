using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.RemoveReportedContent;

/// <summary>
/// Removes what a case is about and closes it. The person is told which rule it broke, and never who reported it.
/// </summary>
public sealed class RemoveReportedContentHandler(ICurrentStaff caller, IReportCases cases, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="caseId">The case.</param>
    /// <param name="rule">The code of the broken rule.</param>
    /// <param name="reason">Why, for the team only.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid caseId, string? rule, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        if (ModerationRules.Rule(rule) is not { } broken)
        {
            return new DecisionResult.Invalid("rule");
        }

        return StaffDecision.TryCreate(access, reason, clock.GetUtcNow()) is { } decision
            ? DecisionResult.From(await cases.RemoveContentAsync(caseId, broken, decision, cancellationToken))
            : new DecisionResult.Invalid("reason");
    }
}
