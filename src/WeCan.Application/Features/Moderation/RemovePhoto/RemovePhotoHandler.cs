using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.RemovePhoto;

/// <summary>
/// Takes one approved photo away and leaves the rest of the profile. The person is told which rule it broke, and never
/// who reported it.
/// </summary>
public sealed class RemovePhotoHandler(ICurrentStaff caller, IPhotoChecks checks, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="photoId">The photo.</param>
    /// <param name="caseId">The case it answers, or null.</param>
    /// <param name="rule">The code of the broken rule.</param>
    /// <param name="reason">Why, for the team only.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid photoId, Guid? caseId, string? rule, string? reason,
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
            ? DecisionResult.From(await checks.RemoveAsync(photoId, caseId, broken, decision, cancellationToken))
            : new DecisionResult.Invalid("reason");
    }
}
