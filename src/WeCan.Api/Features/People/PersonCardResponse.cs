using WeCan.Api.Features.Media;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.People.VisiblePeople;

namespace WeCan.Api.Features.People;

/// <summary>A person as the list shows them.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="Username">Their username.</param>
/// <param name="Age">Their age in years, or null when they do not show it.</param>
/// <param name="Area">The city or municipality they chose. It is not where they are.</param>
/// <param name="SameArea">Whether the caller chose the same one.</param>
/// <param name="DistanceKm">
/// About how many kilometres lie between the two areas, or null in the same area and while the caller has none.
/// </param>
/// <param name="Intents">Codes of what they look for.</param>
/// <param name="SharedInterests">Codes of the interests both have.</param>
/// <param name="Photo">Where to open their main photo.</param>
/// <param name="Contact">What is between them and the caller.</param>
public sealed record PersonCardResponse(Guid UserId, string DisplayName, string Username, int? Age, AreaResponse Area,
    bool SameArea, int? DistanceKm, IReadOnlyList<string> Intents, IReadOnlyList<string> SharedInterests,
    PhotoLinksResponse? Photo, PersonContactResponse Contact)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static PersonCardResponse From(PersonCard card) => new(card.UserId, card.DisplayName, card.Username,
        card.Age, AreaResponse.From(card.Area), card.Distance.IsSameArea, card.Distance.Kilometres, card.Intents,
        card.SharedInterests, card.Photo is { } photo ? PhotoLinksResponse.From(photo) : null,
        PersonContactResponse.From(card.Contact));
}

/// <summary>What is between the caller and another person.</summary>
/// <param name="State">none, request_sent, request_received or connected.</param>
/// <param name="Id">The request to answer or cancel, or the connection. Null for none.</param>
public sealed record PersonContactResponse(string State, Guid? Id)
{
    /// <summary>Maps the application's contact to the contract.</summary>
    internal static PersonContactResponse From(PersonContact contact) => new(contact.State, contact.Id);
}
