using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.UnregisterFromEvent;

/// <summary>Gives a seat back. No reason is asked for.</summary>
public sealed class UnregisterFromEventHandler(FeatureGate gate, IEventRegistrations registrations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        return entry.Refusal
            ?? await registrations.UnregisterAsync(entry.UserId, eventId, clock.GetUtcNow(), cancellationToken);
    }
}
