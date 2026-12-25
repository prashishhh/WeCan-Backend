using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Events.RemoveEventCover;

/// <summary>Takes the cover of an event away, and one that waits for its check.</summary>
public sealed class RemoveEventCoverHandler(FeatureGate gate, ICovers covers, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        return entry.Refusal ?? await covers.RemoveAsync(entry.UserId,
            new CoverSubject(PhotoPurpose.EventCover, eventId), clock.GetUtcNow(), cancellationToken);
    }
}
