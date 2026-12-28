using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.CreateActivity;

/// <summary>Saves a new activity as a draft, which its host publishes after looking at it.</summary>
public sealed class CreateActivityHandler(FeatureGate gate, ActivityPlanCheck check, IActivities activities,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">What the host entered.</param>
    /// <param name="clientId">Given by the app, the same for every attempt to save this draft. Null without one.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(ActivityCommand command, Guid? clientId,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Guid>.Refused(refusal);
        }

        if (clientId == Guid.Empty)
        {
            return new Outcome<Guid>.Refused(new Refusal.Invalid("clientActivityId"));
        }

        return await check.CheckAsync(command, cancellationToken) switch
        {
            Outcome<ActivityPlan>.Done plan =>
                await activities.CreateAsync(entry.UserId, plan.Value, clientId, clock.GetUtcNow(), cancellationToken),
            Outcome<ActivityPlan>.Refused wrong => new Outcome<Guid>.Refused(wrong.Reason),
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
