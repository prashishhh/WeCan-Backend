using WeCan.Application.Features.Discovery.Cards;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Application.Features.Discovery.GetDiscoveryHome;

/// <summary>
/// The first screen of Discovery: the first few of each list. The list of a feature that is switched off is null, and one
/// without anything to show is empty.
/// </summary>
/// <param name="Area">The saved city or municipality, or null before one was chosen.</param>
/// <param name="Missing">Codes of what the profile still needs before the person can take part.</param>
/// <param name="Unread">How many notifications are unread, counted up to a limit.</param>
/// <param name="Session">The person's own open WE CAN NOW session, or null.</param>
/// <param name="People">People who fit best, from all of Nepal. Also null before the person filled in their profile.</param>
/// <param name="Cards">What is on in the area.</param>
public sealed record DiscoveryHome(AreaChoice? Area, IReadOnlyList<string> Missing, int Unread, OwnNowSession? Session,
    IReadOnlyList<PersonCard>? People, DiscoveryCards Cards);
