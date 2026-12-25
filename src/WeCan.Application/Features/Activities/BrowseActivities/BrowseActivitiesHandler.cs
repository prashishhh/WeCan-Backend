using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.BrowseActivities;

/// <summary>Lists coming public activities, the soonest first.</summary>
public sealed class BrowseActivitiesHandler(FeatureGate gate, IActivities activities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The filter and the page, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Page<ActivityCard>>> HandleAsync(BrowseActivitiesCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        ArgumentNullException.ThrowIfNull(command);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<ActivityCard>>.Refused(refusal);
        }

        if (PlanFilter.TryCreate(command.Categories, command.AreaCode, command.From, command.To, command.CommunityId,
                command.PlaceId, command.Text) is not { } filter
            || PageRequest.TryCreate(command.Cursor, command.Limit) is not { } page)
        {
            return new Outcome<Page<ActivityCard>>.Refused(new Refusal.Invalid());
        }

        return await activities.BrowseAsync(entry.UserId, filter, page, clock.GetUtcNow(), cancellationToken);
    }
}
