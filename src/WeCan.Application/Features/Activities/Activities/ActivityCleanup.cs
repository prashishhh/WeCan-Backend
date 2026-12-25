using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Activities.Activities;

/// <summary>Removes what is left of activities that closed some time ago. Finished plans stay (decision C33).</summary>
public sealed class ActivityCleanup(IActivities activities, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "activities";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        activities.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
