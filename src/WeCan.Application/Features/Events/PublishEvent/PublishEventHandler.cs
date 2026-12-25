using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Events;

namespace WeCan.Application.Features.Events.PublishEvent;

/// <summary>Shows a draft to others, or sends an organizer's first event to staff.</summary>
public sealed class PublishEventHandler(FeatureGate gate, IEvents events, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<string>> HandleAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<string>.Refused(refusal);
        }

        return await events.PublishAsync(entry.UserId, eventId, clock.GetUtcNow(), cancellationToken) switch
        {
            Outcome<EventState>.Done done => new Outcome<string>.Done(EventCodes.Code(done.Value)),
            Outcome<EventState>.Refused no => new Outcome<string>.Refused(no.Reason),
            _ => throw new InvalidOperationException("Unexpected publish outcome.")
        };
    }
}
