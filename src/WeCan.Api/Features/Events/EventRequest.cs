using System.Text.Json.Serialization;
using WeCan.Application.Features.Events.Events;

namespace WeCan.Api.Features.Events;

/// <summary>What an organizer enters. A change sends every field again.</summary>
/// <param name="Title">Up to 80 characters on one line.</param>
/// <param name="Description">Up to 2,000 characters.</param>
/// <param name="Category">A code from the list of categories.</param>
/// <param name="AreaCode">A city or municipality.</param>
/// <param name="StartsAt">In the future, at most 180 days ahead.</param>
/// <param name="EndsAt">After the start, at most 14 days later.</param>
/// <param name="TimeZone">A name from the IANA list, such as Asia/Kathmandu.</param>
/// <param name="Capacity">How many people can register, 1 to 1,000. The organizer takes no seat.</param>
/// <param name="Visibility">public, or community for the members of communityId.</param>
/// <param name="Venue">Where it takes place, up to 200 characters. Everyone sees it. Null for one that is only online.</param>
/// <param name="OnlineLink">An https address, up to 500 characters. Only registered people see it. Null without one.</param>
/// <param name="RegistrationEndsAt">Until when people register, not after the start, which is the default.</param>
/// <param name="CommunityId">A community of the caller that it belongs to, or null.</param>
/// <param name="PlaceId">
/// A place from GET /places in the same area, or null. Without a venue, its name and address are used.
/// </param>
/// <param name="ClientEventId">
/// A random identifier from the app, the same for every attempt to save this draft, so that a lost answer never makes a
/// second one. Only creating uses it.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EventRequest(
    [property: JsonRequired] string Title,
    [property: JsonRequired] string Description,
    [property: JsonRequired] string Category,
    [property: JsonRequired] string AreaCode,
    [property: JsonRequired] DateTimeOffset StartsAt,
    [property: JsonRequired] DateTimeOffset EndsAt,
    [property: JsonRequired] string TimeZone,
    [property: JsonRequired] int Capacity,
    [property: JsonRequired] string Visibility,
    string? Venue = null,
    string? OnlineLink = null,
    DateTimeOffset? RegistrationEndsAt = null,
    Guid? CommunityId = null,
    Guid? PlaceId = null,
    Guid? ClientEventId = null)
{
    /// <summary>Maps the request to the application's command.</summary>
    internal EventCommand ToCommand() => new(Title, Description, Category, AreaCode, StartsAt, EndsAt, TimeZone, Venue,
        PlaceId, OnlineLink, Capacity, RegistrationEndsAt, Visibility, CommunityId);
}
