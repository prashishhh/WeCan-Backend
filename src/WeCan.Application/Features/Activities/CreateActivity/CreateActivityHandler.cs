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
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(ActivityCommand command, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Guid>.Refused(refusal);
        }

        return await check.CheckAsync(command, cancellationToken) switch
        {
            Outcome<ActivityPlan>.Done plan =>
                await activities.CreateAsync(entry.UserId, plan.Value, clock.GetUtcNow(), cancellationToken),
            Outcome<ActivityPlan>.Refused wrong => new Outcome<Guid>.Refused(wrong.Reason),
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
