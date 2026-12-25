using WeCan.Domain.Features.Places;
using WeCan.Domain.Text;

namespace WeCan.Infrastructure.Features.Places.OpenStreetMap;

/// <summary>Decides from its tags whether an entry is a place to show, and what is taken from it.</summary>
/// <remarks>
/// Only public places where people can meet are taken: no home, school, hospital, hotel, bar or place of worship. Website,
/// phone number and the names of mappers are left out. What the tags mean is described at
/// https://wiki.openstreetmap.org/wiki/Map_features.
/// </remarks>
internal static class OsmPlaceTags
{
    /// <summary>What is taken from an entry, apart from its position.</summary>
    internal sealed record Content(string Name, string Category, string? Address, string? OpeningHours,
        IReadOnlyList<string> Facilities);

    /// <summary>What to take from an entry, or null when it is no place to show or has no usable name.</summary>
    public static Content? Read(OsmTags tags)
    {
        if (Category(tags) is not { } category
            || tags["access"] is "private" or "no" || tags["disused"] is "yes" || tags["abandoned"] is "yes"
            || Line(tags["name"] ?? tags["name:en"] ?? tags["name:ne"], PlaceRules.NameMaxLength) is not { } name)
        {
            return null;
        }

        return new Content(name, category, Address(tags),
            Line(tags["opening_hours"], PlaceRules.OpeningHoursMaxLength), Facilities(tags));
    }

    private static string? Category(OsmTags tags) => tags["amenity"] switch
    {
        "cafe" => "cafe",
        "restaurant" or "fast_food" or "food_court" => "restaurant",
        "library" => "library",
        "community_centre" => "community-centre",
        "coworking_space" => "coworking",
        "arts_centre" or "theatre" or "cinema" => "culture",
        "marketplace" => "shopping",
        _ => LeisureCategory(tags["leisure"]) ?? TourismCategory(tags["tourism"]) ?? OtherCategory(tags)
    };

    private static string? LeisureCategory(string? leisure) => leisure switch
    {
        "park" or "garden" => "park",
        "sports_centre" or "stadium" or "pitch" => "sports",
        "fitness_centre" => "fitness",
        _ => null
    };

    private static string? TourismCategory(string? tourism) => tourism switch
    {
        "museum" or "gallery" => "culture",
        "viewpoint" => "viewpoint",
        "attraction" => "attraction",
        _ => null
    };

    private static string? OtherCategory(OsmTags tags) => (tags["historic"], tags["office"], tags["shop"]) switch
    {
        ("monument" or "castle" or "archaeological_site", _, _) => "attraction",
        (_, "coworking", _) => "coworking",
        (_, _, "mall") => "shopping",
        _ => null
    };

    private static string? Address(OsmTags tags)
    {
        if (Line(tags["addr:full"], PlaceRules.AddressMaxLength) is { } full)
        {
            return full;
        }

        string?[] parts =
        [
            string.Join(' ', new[] { tags["addr:housenumber"], tags["addr:street"] }.Where(part => part is not null)),
            tags["addr:place"] ?? tags["addr:neighbourhood"] ?? tags["addr:suburb"], tags["addr:city"]
        ];
        return Line(string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part))),
            PlaceRules.AddressMaxLength);
    }

    private static List<string> Facilities(OsmTags tags)
    {
        var found = new List<string>();
        if (tags["outdoor_seating"] is { } seating && seating != "no")
        {
            found.Add("outdoor_seating");
        }

        if (tags["toilets"] is "yes")
        {
            found.Add("toilets");
        }

        if (tags["wheelchair"] is "yes" or "designated")
        {
            found.Add("wheelchair");
        }

        if (tags["internet_access"] is "wlan" or "yes")
        {
            found.Add("wifi");
        }

        return found;
    }

    private static string? Line(string? text, int maxLength) =>
        PlainText.TryClean(text, maxLength) is { } clean && !clean.Contains('\n', StringComparison.Ordinal)
            ? clean : null;
}
