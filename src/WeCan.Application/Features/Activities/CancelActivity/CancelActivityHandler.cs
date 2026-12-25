using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.CancelActivity;

/// <summary>Calls an activity off and tells every member.</summary>
public sealed class CancelActivityHandler(FeatureGate gate, IActivities activities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid activityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        return entry.Refusal
            ?? await activities.CancelAsync(entry.UserId, activityId, clock.GetUtcNow(), cancellationToken);
    }
}
