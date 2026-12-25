using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.RemoveEventRegistration;

/// <summary>Takes a person's seat away, by the organizer.</summary>
public sealed class RemoveEventRegistrationHandler(FeatureGate gate, IEventRegistrations registrations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid eventId, Guid userId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        return entry.Refusal
            ?? await registrations.RemoveAsync(entry.UserId, eventId, userId, clock.GetUtcNow(), cancellationToken);
    }
}
