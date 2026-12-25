using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.SubmitCommunity;

/// <summary>Sends a draft to staff, who open it.</summary>
public sealed class SubmitCommunityHandler(FeatureGate gate, ICommunities communities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal
            ?? await communities.SubmitAsync(entry.UserId, communityId, clock.GetUtcNow(), cancellationToken);
    }
}
