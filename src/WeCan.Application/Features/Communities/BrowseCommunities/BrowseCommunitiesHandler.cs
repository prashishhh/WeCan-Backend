using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.BrowseCommunities;

/// <summary>Lists active communities that can be found, the newest first.</summary>
public sealed class BrowseCommunitiesHandler(FeatureGate gate, ICommunities communities)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The filter and the page, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<Outcome<Page<CommunityCard>>> HandleAsync(BrowseCommunitiesCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        ArgumentNullException.ThrowIfNull(command);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<CommunityCard>>.Refused(refusal);
        }

        return CommunityFilter.TryCreate(command.Categories, command.AreaCode, command.Scope, command.Text) is { } filter
            && PageRequest.TryCreate(command.Cursor, command.Limit) is { } page
                ? await communities.BrowseAsync(entry.UserId, filter, page, cancellationToken)
                : new Outcome<Page<CommunityCard>>.Refused(new Refusal.Invalid());
    }
}
