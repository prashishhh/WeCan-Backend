using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.UpdateEvent;

/// <summary>Replaces what an event says, before it starts.</summary>
public sealed class UpdateEventHandler(FeatureGate gate, EventPlanCheck check, IEvents events,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="command">What the organizer entered. It replaces everything.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid eventId, EventCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        if (entry.Refusal is not null)
        {
            return entry.Refusal;
        }

        return await check.CheckAsync(command, isNew: false, cancellationToken) switch
        {
            Outcome<EventPlan>.Done plan => await events.UpdateAsync(entry.UserId, eventId, plan.Value,
                clock.GetUtcNow(), cancellationToken),
            Outcome<EventPlan>.Refused wrong => wrong.Reason,
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
