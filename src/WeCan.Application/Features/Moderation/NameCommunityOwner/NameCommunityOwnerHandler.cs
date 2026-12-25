using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.OwnerlessCommunities;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.NameCommunityOwner;

/// <summary>Gives a community without an owner a new one from its members, before it closes.</summary>
public sealed class NameCommunityOwnerHandler(ICurrentStaff caller, IOwnerlessCommunities communities,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="userId">The member who becomes the owner.</param>
    /// <param name="reason">Why this person, for the team only.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid communityId, Guid userId, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        return StaffDecision.TryCreate(access, reason, clock.GetUtcNow()) is { } decision
            ? DecisionResult.From(await communities.NameOwnerAsync(communityId, userId, decision, cancellationToken))
            : new DecisionResult.Invalid("reason");
    }
}
