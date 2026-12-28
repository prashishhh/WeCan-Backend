using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.GetActivity;

/// <summary>Reads one activity as the caller may see it.</summary>
public sealed class GetActivityHandler(FeatureGate gate, IActivities activities, ISavedItems saved, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<ActivityDetails>> HandleAsync(Guid activityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<ActivityDetails>.Refused(refusal);
        }

        var found = await activities.GetAsync(entry.UserId, activityId, clock.GetUtcNow(), cancellationToken);
        return found is Outcome<ActivityDetails>.Done(var details)
            ? new Outcome<ActivityDetails>.Done(details with
            {
                IsSaved = await saved.HasAsync(entry.UserId, SavedItemType.Activity, activityId, cancellationToken)
            })
            : found;
    }
}
