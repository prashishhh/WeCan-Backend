using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.GetCommunity;

/// <summary>Opens one community.</summary>
public sealed class GetCommunityHandler(FeatureGate gate, ICommunities communities, ISavedItems saved)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<CommunityDetails>> HandleAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<CommunityDetails>.Refused(refusal);
        }

        var found = await communities.GetAsync(entry.UserId, communityId, cancellationToken);
        return found is Outcome<CommunityDetails>.Done(var details)
            ? new Outcome<CommunityDetails>.Done(details with
            {
                IsSaved = await saved.HasAsync(entry.UserId, SavedItemType.Community, communityId, cancellationToken)
            })
            : found;
    }
}
