using WeCan.Api.Features.Activities;
using WeCan.Api.Features.Communities;
using WeCan.Api.Features.Events;
using WeCan.Api.Features.Opportunities;
using WeCan.Api.Features.Places;
using WeCan.Application.Features.Discovery.Cards;

namespace WeCan.Api.Features.Discovery.SearchDiscovery;

/// <summary>The first cards a search finds in each list. A list is null while its feature is switched off.</summary>
/// <param name="Activities">Coming activities, the soonest first.</param>
/// <param name="Events">Coming events, the soonest first.</param>
/// <param name="Communities">Communities, the newest first.</param>
/// <param name="Places">Places, by name.</param>
/// <param name="Opportunities">Listings, the newest first.</param>
public sealed record DiscoverySearchResponse(IReadOnlyList<ActivityCardResponse>? Activities,
    IReadOnlyList<EventCardResponse>? Events, IReadOnlyList<CommunityCardResponse>? Communities,
    IReadOnlyList<PlaceCardResponse>? Places, IReadOnlyList<OpportunityCardResponse>? Opportunities)
{
    /// <summary>Maps the application's cards to the contract.</summary>
    internal static DiscoverySearchResponse From(DiscoveryCards cards) => new(
        CardList.From(cards.Activities, ActivityCardResponse.From), CardList.From(cards.Events, EventCardResponse.From),
        CardList.From(cards.Communities, CommunityCardResponse.From),
        CardList.From(cards.Places, PlaceCardResponse.From),
        CardList.From(cards.Opportunities, OpportunityCardResponse.From));
}
