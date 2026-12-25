using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.RegisterForEvent;

/// <summary>Takes a seat at an event. No approval is needed.</summary>
public sealed class RegisterForEventHandler(FeatureGate gate, IEventRegistrations registrations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        return entry.Refusal
            ?? await registrations.RegisterAsync(entry.UserId, eventId, clock.GetUtcNow(), cancellationToken);
    }
}
