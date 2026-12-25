using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.GetEvent;

/// <summary>Reads one event as the caller may see it.</summary>
public sealed class GetEventHandler(FeatureGate gate, IEvents events, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<EventDetails>> HandleAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<EventDetails>.Refused(refusal);
        }

        return await events.GetAsync(entry.UserId, eventId, clock.GetUtcNow(), cancellationToken);
    }
}
