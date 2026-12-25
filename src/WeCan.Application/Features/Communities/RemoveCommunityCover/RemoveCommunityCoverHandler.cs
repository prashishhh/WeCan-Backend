using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Communities.RemoveCommunityCover;

/// <summary>Takes the cover of a community away, and one that waits for its check.</summary>
public sealed class RemoveCommunityCoverHandler(FeatureGate gate, ICovers covers, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal ?? await covers.RemoveAsync(entry.UserId,
            new CoverSubject(PhotoPurpose.CommunityCover, communityId), clock.GetUtcNow(), cancellationToken);
    }
}
