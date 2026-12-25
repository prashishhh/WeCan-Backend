using WeCan.Application.Features.Places.RefreshPlaces;
using WeCan.Domain.Features.Places;

namespace WeCan.Infrastructure.Features.Places.OpenStreetMap;

/// <summary>Finds the places in an extract.</summary>
/// <remarks>
/// A small place is one point. A park or a mall is an outline, whose points stand elsewhere in the file, or a group of
/// outlines. The file is therefore read three times: for the places, for the outlines of groups and for the points. This
/// keeps only what is needed in memory. The position of an outline is the middle of the box around it.
/// </remarks>
internal static class OsmPlaceFinder
{
    private sealed record Outline(string ExternalId, OsmPlaceTags.Content Content, IReadOnlyList<long> Links);

    /// <summary>All places of the extract, by the order of their entries. The stream must allow going back.</summary>
    public static async Task<IReadOnlyList<SourcePlace>> FindAsync(Stream extract, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(extract);
        var places = new List<SourcePlace>();
        List<Outline> ways = [], groups = [];
        await ReadFromStartAsync(extract, new OsmExtract.Visitor
        {
            Node = (id, latitude, longitude, tags) =>
            {
                if (OsmPlaceTags.Read(tags) is { } content)
                {
                    Add(places, $"node/{id}", content, latitude, longitude);
                }
            },
            Way = (id, nodes, tags) =>
            {
                if (OsmPlaceTags.Read(tags) is { } content)
                {
                    ways.Add(new Outline($"way/{id}", content, nodes));
                }
            },
            Relation = (id, members, tags) =>
            {
                if (tags["type"] is "multipolygon" && OsmPlaceTags.Read(tags) is { } content)
                {
                    groups.Add(new Outline($"relation/{id}", content, members));
                }
            }
        }, cancellationToken);

        var nodesOfWay = groups.SelectMany(group => group.Links).Distinct()
            .ToDictionary(id => id, _ => (IReadOnlyList<long>)[]);
        await ReadFromStartAsync(extract, new OsmExtract.Visitor
        {
            Way = (id, nodes, _) =>
            {
                if (nodesOfWay.ContainsKey(id))
                {
                    nodesOfWay[id] = nodes;
                }
            }
        }, cancellationToken);

        Outline[] outlines =
        [
            .. ways, .. groups.Select(group => group with { Links = [.. group.Links.SelectMany(id => nodesOfWay[id])] })
        ];
        var positions = outlines.SelectMany(outline => outline.Links).Distinct()
            .ToDictionary(id => id, _ => ((double Latitude, double Longitude)?)null);
        await ReadFromStartAsync(extract, new OsmExtract.Visitor
        {
            Node = (id, latitude, longitude, _) =>
            {
                if (positions.ContainsKey(id))
                {
                    positions[id] = (latitude, longitude);
                }
            }
        }, cancellationToken);

        foreach (var outline in outlines)
        {
            // An extract is cut at the border, so a point can be missing. The others still show where the place is.
            var points = outline.Links.Select(id => positions[id]).OfType<(double Latitude, double Longitude)>()
                .ToArray();
            if (points.Length > 0)
            {
                Add(places, outline.ExternalId, outline.Content,
                    (points.Min(point => point.Latitude) + points.Max(point => point.Latitude)) / 2,
                    (points.Min(point => point.Longitude) + points.Max(point => point.Longitude)) / 2);
            }
        }

        return places;
    }

    private static Task ReadFromStartAsync(Stream extract, OsmExtract.Visitor visitor,
        CancellationToken cancellationToken)
    {
        extract.Seek(0, SeekOrigin.Begin);
        return OsmExtract.ReadAsync(extract, visitor, cancellationToken);
    }

    private static void Add(List<SourcePlace> places, string externalId, OsmPlaceTags.Content content, double latitude,
        double longitude)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || Math.Abs(latitude) > 90
            || Math.Abs(longitude) > 180)
        {
            throw new InvalidDataException("The extract holds a position outside the world.");
        }

        places.Add(new SourcePlace(externalId, content.Name, content.Category, content.Address, Round(latitude),
            Round(longitude), content.OpeningHours, content.Facilities));
    }

    private static decimal Round(double degrees) =>
        Math.Round((decimal)degrees, PlaceRules.PositionDigits, MidpointRounding.AwayFromZero);
}
