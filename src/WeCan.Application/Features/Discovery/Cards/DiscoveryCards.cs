using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Places.Places;

namespace WeCan.Application.Features.Discovery.Cards;

/// <summary>
/// The first few cards of each list. The list of a feature that is switched off is null, and one without anything to show
/// is empty.
/// </summary>
/// <param name="Activities">Coming public activities, the soonest first.</param>
/// <param name="Events">Coming public events, the soonest first.</param>
/// <param name="Communities">Active communities, the newest first.</param>
/// <param name="Places">Places, by name.</param>
/// <param name="Opportunities">Open listings, the newest first.</param>
public sealed record DiscoveryCards(IReadOnlyList<ActivityCard>? Activities, IReadOnlyList<EventCard>? Events,
    IReadOnlyList<CommunityCard>? Communities, IReadOnlyList<PlaceCard>? Places,
    IReadOnlyList<OpportunityCard>? Opportunities);
