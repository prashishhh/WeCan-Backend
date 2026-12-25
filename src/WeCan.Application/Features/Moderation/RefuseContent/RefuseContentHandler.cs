using WeCan.Application.Features.Moderation.ContentChecks;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.RefuseContent;

/// <summary>Gives content back to its owner as a draft, with the words they read.</summary>
public sealed class RefuseContentHandler(ICurrentStaff caller, IContentChecks checks, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="checkId">The check.</param>
    /// <param name="message">What the owner is told. It is also kept as the reason of the decision.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid checkId, string? message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        return StaffDecision.TryCreate(access, message, clock.GetUtcNow()) is { } decision
            ? DecisionResult.From(await checks.DecideAsync(checkId, approve: false, decision, cancellationToken))
            : new DecisionResult.Invalid("message");
    }
}
