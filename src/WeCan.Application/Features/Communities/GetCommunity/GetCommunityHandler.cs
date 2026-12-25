using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.GetCommunity;

/// <summary>Opens one community.</summary>
public sealed class GetCommunityHandler(FeatureGate gate, ICommunities communities)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<CommunityDetails>> HandleAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<CommunityDetails>.Refused(refusal)
            : await communities.GetAsync(entry.UserId, communityId, cancellationToken);
    }
}
