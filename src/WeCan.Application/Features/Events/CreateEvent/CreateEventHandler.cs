using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.CreateEvent;

/// <summary>Saves a new event as a draft.</summary>
public sealed class CreateEventHandler(FeatureGate gate, EventPlanCheck check, IEvents events,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">What the organizer entered.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(EventCommand command, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Guid>.Refused(refusal);
        }

        return await check.CheckAsync(command, isNew: true, cancellationToken) switch
        {
            Outcome<EventPlan>.Done plan =>
                await events.CreateAsync(entry.UserId, plan.Value, clock.GetUtcNow(), cancellationToken),
            Outcome<EventPlan>.Refused wrong => new Outcome<Guid>.Refused(wrong.Reason),
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
