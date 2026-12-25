using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.BrowseOpportunities;

/// <summary>Lists open opportunities, the newest first.</summary>
public sealed class BrowseOpportunitiesHandler(FeatureGate gate, IOpportunities opportunities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The filter and the page, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Page<OpportunityCard>>> HandleAsync(BrowseOpportunitiesCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<OpportunityCard>>.Refused(refusal);
        }

        if (OpportunityFilter.TryCreate(command.Categories, command.Skills, command.WorkArrangement, command.AreaCode,
                command.CommunityId, command.Text) is not { } filter
            || PageRequest.TryCreate(command.Cursor, command.Limit) is not { } page)
        {
            return new Outcome<Page<OpportunityCard>>.Refused(new Refusal.Invalid());
        }

        return await opportunities.BrowseAsync(entry.UserId, filter, page, clock.GetUtcNow(), cancellationToken);
    }
}
