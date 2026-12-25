using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.BrowseEvents;

/// <summary>Lists coming public events, the soonest first.</summary>
public sealed class BrowseEventsHandler(FeatureGate gate, IEvents events, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The filter and the page, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Page<EventCard>>> HandleAsync(BrowseEventsCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        ArgumentNullException.ThrowIfNull(command);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<EventCard>>.Refused(refusal);
        }

        if (PlanFilter.TryCreate(command.Categories, command.AreaCode, command.From, command.To, command.CommunityId,
                command.PlaceId, command.Text) is not { } filter
            || PageRequest.TryCreate(command.Cursor, command.Limit) is not { } page)
        {
            return new Outcome<Page<EventCard>>.Refused(new Refusal.Invalid());
        }

        return await events.BrowseAsync(entry.UserId, filter, page, clock.GetUtcNow(), cancellationToken);
    }
}
