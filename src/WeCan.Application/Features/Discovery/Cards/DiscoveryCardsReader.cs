using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.Cards;

/// <summary>Reads the first few cards of each list, as that list itself would show them.</summary>
/// <remarks>
/// Every list comes from the feature that owns it, which applies its own access rules, so nothing appears here that a
/// person cannot find in the list. The lists are read side by side.
/// </remarks>
public sealed class DiscoveryCardsReader(IActivities activities, IEvents events, ICommunities communities, IPlaces places,
    IOpportunities opportunities)
{
    /// <summary>How many cards a list has.</summary>
    public const int Shown = 6;

    private static readonly PageRequest FirstFew = new(After: null, Shown);

    /// <summary>Reads the lists of the features that are on.</summary>
    /// <param name="userId">The account that looks.</param>
    /// <param name="on">The features that are switched on.</param>
    /// <param name="areaCode">
    /// A checked area code, or null for all of Nepal. Communities and listings without an area belong to every area.
    /// </param>
    /// <param name="text">A checked search, or null for everything.</param>
    /// <param name="now">The moment from which something is still to come.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<DiscoveryCards> ReadAsync(Guid userId, IReadOnlySet<DiscoveryFeature> on, string? areaCode,
        string? text, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(on);
        var plans = PlanFilter.TryCreate(areaCode: areaCode, text: text)!;
        var groups = CommunityFilter.TryCreate(areaCode: areaCode, text: text)! with { OrWithoutArea = true };
        var spots = PlaceFilter.TryCreate(areaCode: areaCode, text: text)!;
        var listings = OpportunityFilter.TryCreate(areaCode: areaCode, text: text)! with { OrWithoutArea = true };

        var shownActivities = ReadAsync(DiscoveryFeature.Activities,
            () => activities.BrowseAsync(userId, plans, FirstFew, now, cancellationToken));
        var shownEvents = ReadAsync(DiscoveryFeature.Events,
            () => events.BrowseAsync(userId, plans, FirstFew, now, cancellationToken));
        var shownCommunities = ReadAsync(DiscoveryFeature.Communities,
            () => communities.BrowseAsync(userId, groups, FirstFew, cancellationToken));
        var shownPlaces = ReadAsync(DiscoveryFeature.Places,
            () => places.BrowseAsync(userId, spots, FirstFew, cancellationToken));
        var shownOpportunities = ReadAsync(DiscoveryFeature.Opportunities,
            () => opportunities.BrowseAsync(userId, listings, FirstFew, now, cancellationToken));
        await Task.WhenAll(shownActivities, shownEvents, shownCommunities, shownPlaces, shownOpportunities);

        return new DiscoveryCards(await shownActivities, await shownEvents, await shownCommunities, await shownPlaces,
            await shownOpportunities);

        // An account that lost its access a moment ago gets no cards. Its next request is refused.
        async Task<IReadOnlyList<T>?> ReadAsync<T>(DiscoveryFeature feature, Func<Task<Outcome<Page<T>>>> browse) =>
            on.Contains(feature) && await browse() is Outcome<Page<T>>.Done found ? found.Value.Items : null;
    }
}
