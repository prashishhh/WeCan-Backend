using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.TransferCommunity;

/// <summary>Hands a community over to one of its members.</summary>
public sealed class TransferCommunityHandler(FeatureGate gate, ICommunityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="userId">The other person.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid communityId, Guid userId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal
            ?? await members.TransferAsync(entry.UserId, communityId, userId, clock.GetUtcNow(), cancellationToken);
    }
}
