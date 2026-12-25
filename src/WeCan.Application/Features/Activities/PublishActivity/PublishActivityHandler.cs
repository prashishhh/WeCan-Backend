using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.PublishActivity;

/// <summary>Shows a draft to others and opens its group chat.</summary>
public sealed class PublishActivityHandler(FeatureGate gate, IActivities activities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid activityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        return entry.Refusal
            ?? await activities.PublishAsync(entry.UserId, activityId, clock.GetUtcNow(), cancellationToken);
    }
}
