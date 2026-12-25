using WeCan.Api.Features.Activities;
using WeCan.Api.Features.Communities;
using WeCan.Api.Features.Events;
using WeCan.Api.Features.Now.GetOwnNow;
using WeCan.Api.Features.Opportunities;
using WeCan.Api.Features.People;
using WeCan.Api.Features.Places;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Discovery.GetDiscoveryHome;

namespace WeCan.Api.Features.Discovery.GetDiscoveryHome;

/// <summary>The first screen of Discovery. A list is null while its feature is switched off.</summary>
/// <param name="Area">The saved city or municipality, or null before one was chosen.</param>
/// <param name="Missing">
/// What the profile still needs before the caller can take part: intents, interests, area, bio and photo.
/// </param>
/// <param name="Unread">How many notifications are unread. 100 means 100 or more.</param>
/// <param name="NowSession">The caller's own open WE CAN NOW session, or null.</param>
/// <param name="People">Who fits best, from all of Nepal. Also null before the caller filled in their profile.</param>
/// <param name="Activities">Coming activities in the area, the soonest first.</param>
/// <param name="Events">Coming events in the area, the soonest first.</param>
/// <param name="Communities">Communities of the area, and those without one, the newest first.</param>
/// <param name="Places">Places in the area, by name.</param>
/// <param name="Opportunities">Listings in the area, and those without one, the newest first.</param>
public sealed record DiscoveryHomeResponse(AreaResponse? Area, IReadOnlyList<string> Missing, int Unread,
    OwnNowSessionResponse? NowSession, IReadOnlyList<PersonCardResponse>? People,
    IReadOnlyList<ActivityCardResponse>? Activities, IReadOnlyList<EventCardResponse>? Events,
    IReadOnlyList<CommunityCardResponse>? Communities, IReadOnlyList<PlaceCardResponse>? Places,
    IReadOnlyList<OpportunityCardResponse>? Opportunities)
{
    /// <summary>Maps the application's screen to the contract.</summary>
    internal static DiscoveryHomeResponse From(DiscoveryHome home) => new(
        home.Area is { } area ? AreaResponse.From(area) : null, home.Missing, home.Unread,
        home.Session is { } session ? OwnNowSessionResponse.From(session) : null,
        CardList.From(home.People, PersonCardResponse.From),
        CardList.From(home.Cards.Activities, ActivityCardResponse.From),
        CardList.From(home.Cards.Events, EventCardResponse.From),
        CardList.From(home.Cards.Communities, CommunityCardResponse.From),
        CardList.From(home.Cards.Places, PlaceCardResponse.From),
        CardList.From(home.Cards.Opportunities, OpportunityCardResponse.From));
}
