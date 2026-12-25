using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.CreateCommunity;

/// <summary>Saves a new community as a draft, which its owner sends to staff after looking at it.</summary>
public sealed class CreateCommunityHandler(FeatureGate gate, CommunityPlanCheck check, ICommunities communities,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">What the owner entered.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(CommunityCommand command, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Guid>.Refused(refusal);
        }

        return await check.CheckAsync(command, cancellationToken) switch
        {
            Outcome<CommunityPlan>.Done plan =>
                await communities.CreateAsync(entry.UserId, plan.Value, clock.GetUtcNow(), cancellationToken),
            Outcome<CommunityPlan>.Refused wrong => new Outcome<Guid>.Refused(wrong.Reason),
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
