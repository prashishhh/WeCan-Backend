using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.UpdateCommunity;

/// <summary>Replaces what a community says about itself. The same texts are refused as for a new one.</summary>
public sealed class UpdateCommunityHandler(FeatureGate gate, CommunityPlanCheck check, ICommunities communities,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="command">Every value again, also the unchanged ones.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<ChangedContent>> HandleAsync(Guid communityId, CommunityCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<ChangedContent>.Refused(refusal);
        }

        return await check.CheckAsync(command, cancellationToken) switch
        {
            Outcome<CommunityPlan>.Done plan => await communities.UpdateAsync(entry.UserId, communityId, plan.Value,
                clock.GetUtcNow(), cancellationToken),
            Outcome<CommunityPlan>.Refused wrong => new Outcome<ChangedContent>.Refused(wrong.Reason),
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
