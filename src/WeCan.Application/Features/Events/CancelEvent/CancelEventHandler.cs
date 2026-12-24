using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.CancelEvent;

/// <summary>Calls an event off. Everyone registered is told.</summary>
public sealed class CancelEventHandler(FeatureGate gate, IEvents events, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        return entry.Refusal
            ?? await events.CancelAsync(entry.UserId, eventId, clock.GetUtcNow(), cancellationToken);
    }
}
