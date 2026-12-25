using System.Text.Json.Serialization;
using WeCan.Application.Features.Moderation.Places;

namespace WeCan.Api.Features.Moderation;

/// <summary>Everything a place says.</summary>
/// <param name="Name">Its name, up to 120 characters.</param>
/// <param name="Category">A code of the place categories, such as cafe.</param>
/// <param name="Latitude">Its position. The city or municipality follows from it.</param>
/// <param name="Longitude">Its position.</param>
/// <param name="Address">Its address, up to 200 characters, or null when only the area is known.</param>
/// <param name="OpeningHours">Up to 255 characters, such as Mo-Fr 09:00-17:00, or null when nobody knows them.</param>
/// <param name="Facilities">outdoor_seating, toilets, wheelchair and wifi.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlaceContentRequest([property: JsonRequired] string Name,
    [property: JsonRequired] string Category, [property: JsonRequired] decimal Latitude,
    [property: JsonRequired] decimal Longitude, string? Address = null, string? OpeningHours = null,
    IReadOnlyList<string>? Facilities = null)
{
    /// <summary>Maps the request to the application's input.</summary>
    internal PlaceInput ToInput() => new(Name, Category, Address, Latitude, Longitude, OpeningHours, Facilities);
}
