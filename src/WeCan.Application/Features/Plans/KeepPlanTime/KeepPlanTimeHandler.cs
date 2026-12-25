namespace WeCan.Application.Features.Plans.KeepPlanTime;

/// <summary>Reminds of the plans that start soon and completes those that are over.</summary>
public sealed class KeepPlanTimeHandler(IEnumerable<IPlanTimes> plans, TimeProvider clock)
{
    /// <summary>Runs once for every feature, and returns how many plans were handled.</summary>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var handled = 0;
        foreach (var feature in plans)
        {
            handled += await feature.KeepTimeAsync(clock.GetUtcNow(), cancellationToken);
        }

        return handled;
    }
}
