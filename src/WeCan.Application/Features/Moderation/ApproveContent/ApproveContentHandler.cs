using WeCan.Application.Features.Moderation.ContentChecks;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.ApproveContent;

/// <summary>Opens content to others, and tells its owner.</summary>
public sealed class ApproveContentHandler(ICurrentStaff caller, IContentChecks checks, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<DecisionResult> HandleAsync(Guid checkId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { } access
            ? DecisionResult.From(await checks.DecideAsync(checkId, approve: true,
                StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken))
            : new DecisionResult.Forbidden();
    }
}
