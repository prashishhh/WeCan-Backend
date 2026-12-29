using System.Text.Json.Serialization;
using WeCan.Application.Features.Activities.Activities;

namespace WeCan.Api.Features.Activities;

/// <summary>What a host enters. A change sends every field again.</summary>
/// <param name="Title">Up to 80 characters on one line.</param>
/// <param name="Description">Up to 1,000 characters.</param>
/// <param name="Category">A code from the list of categories.</param>
/// <param name="AreaCode">A city or municipality.</param>
/// <param name="StartsAt">In the future, at most 90 days ahead.</param>
/// <param name="EndsAt">After the start, at most 7 days later.</param>
/// <param name="TimeZone">A name from the IANA list, such as Asia/Kathmandu.</param>
/// <param name="Capacity">2 to 50, with the host.</param>
/// <param name="Joining">open or approval.</param>
/// <param name="Visibility">public, invite_only, or community for the members of communityId.</param>
/// <param name="MeetingPlace">A public place, up to 200 characters, or null.</param>
/// <param name="PlaceId">
/// A place from GET /places in the same area, or null. Without a meetingPlace, its name and address are used.
/// </param>
/// <param name="PlaceShownTo">members, which is the default, or everyone.</param>
/// <param name="CostNote">Information about costs, up to 140 characters, or null. The app takes no money.</param>
/// <param name="CommunityId">A community of the caller that it belongs to, or null.</param>
/// <param name="ClientActivityId">
/// A random identifier from the app, the same for every attempt to save this draft, so that a lost answer never makes a
/// second one. Only creating uses it.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ActivityRequest(
    [property: JsonRequired] string Title,
    [property: JsonRequired] string Description,
    [property: JsonRequired] string Category,
    [property: JsonRequired] string AreaCode,
    [property: JsonRequired] DateTimeOffset StartsAt,
    [property: JsonRequired] DateTimeOffset EndsAt,
    [property: JsonRequired] string TimeZone,
    [property: JsonRequired] int Capacity,
    [property: JsonRequired] string Joining,
    [property: JsonRequired] string Visibility,
    string? MeetingPlace = null,
    string? PlaceShownTo = null,
    string? CostNote = null,
    Guid? CommunityId = null,
    Guid? PlaceId = null,
    Guid? ClientActivityId = null)
{
    /// <summary>Maps the request to the application's command.</summary>
    internal ActivityCommand ToCommand() => new(Title, Description, Category, AreaCode, StartsAt, EndsAt, TimeZone,
        MeetingPlace, PlaceId, PlaceShownTo, Capacity, Joining, Visibility, CommunityId, CostNote);
}
