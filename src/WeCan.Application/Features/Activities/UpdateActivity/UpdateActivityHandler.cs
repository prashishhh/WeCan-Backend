using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.UpdateActivity;

/// <summary>Replaces what an activity says, before it starts.</summary>
public sealed class UpdateActivityHandler(FeatureGate gate, ActivityPlanCheck check, IActivities activities,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="command">What the host entered. It replaces everything.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid activityId, ActivityCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        if (entry.Refusal is not null)
        {
            return entry.Refusal;
        }

        return await check.CheckAsync(command, cancellationToken) switch
        {
            Outcome<ActivityPlan>.Done plan => await activities.UpdateAsync(entry.UserId, activityId, plan.Value,
                clock.GetUtcNow(), cancellationToken),
            Outcome<ActivityPlan>.Refused wrong => wrong.Reason,
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
