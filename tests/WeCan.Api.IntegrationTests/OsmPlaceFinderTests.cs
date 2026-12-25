using System.IO.Compression;
using System.Text;
using WeCan.Application.Features.Places.RefreshPlaces;
using WeCan.Infrastructure.Features.Places.OpenStreetMap;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Reading an extract of OpenStreetMap: a real file with every kind of entry, and broken ones.</summary>
/// <remarks>
/// <c>Samples/places.osm.pbf</c> was written with pyosmium, the tool of the OpenStreetMap community, and not with code of
/// this repository. Its entries are made up.
/// </remarks>
public sealed class OsmPlaceFinderTests
{
    private static readonly string Sample = Path.Combine(AppContext.BaseDirectory, "Samples", "places.osm.pbf");

    [Fact]
    public async Task APointAnOutlineAndAGroupOfOutlinesAreFoundAsync()
    {
        await using var file = File.OpenRead(Sample);
        var places = await OsmPlaceFinder.FindAsync(file, CancellationToken.None);

        // The file also holds a place without a name, a private one, a hospital, a street and a route.
        Assert.Equal(["node/1", "node/6", "way/20", "relation/30"], places.Select(place => place.ExternalId));
        var cafe = places[0];
        Assert.Equal(("Himalayan Java", "cafe", "Tridevi Marg, Kathmandu", 27.71234m, 85.31234m, "Mo-Su 07:00-21:00"),
            (cafe.Name, cafe.CategoryCode, cafe.Address, cafe.Latitude, cafe.Longitude, cafe.OpeningHours));
        Assert.Equal(["outdoor_seating", "wifi"], cafe.Facilities);

        Assert.Equal(("पोखरा पुस्तकालय", "library"), (places[1].Name, places[1].CategoryCode));
        Assert.Null(places[1].Address);
        Assert.Equal(["wheelchair"], places[1].Facilities);

        // The middle of the outline. One point of the group is missing, as at the edge of an extract.
        Assert.Equal(("park", 27.701m, 85.302m), Position(places[2]));
        Assert.Equal(("attraction", 27.81m, 85.41m), Position(places[3]));
    }

    [Fact]
    public async Task ABrokenFileIsNeverHalfReadAsync()
    {
        var whole = await File.ReadAllBytesAsync(Sample);
        foreach (var length in new[] { 0, 3, 40, whole.Length / 2, whole.Length - 1 })
        {
            await RefusedAsync(whole[..length]);
        }

        await RefusedAsync(Encoding.UTF8.GetBytes("<html>Too many requests, come back later.</html>"));
        await RefusedAsync([0x7F, 0xFF, 0xFF, 0xFF, 0]);
    }

    [Fact]
    public async Task AnUnknownFeatureOrPackingIsRefusedAsync()
    {
        // Field 4 of the header names what a reader has to know.
        await RefusedAsync(Block("OSMHeader", [0x22, 7, .. "History"u8]));
        // Field 7 is another way of packing.
        await RefusedAsync(BlockOf("OSMHeader", [0x3A, 1, 0]));
        // An entry that names a text which the block does not hold: a group with a node with the tag 5 = 5.
        await RefusedAsync(
        [
            .. Block("OSMHeader", []),
            .. Block("OSMData", [0x0A, 0, 0x12, 10, 0x0A, 8, 0x08, 2, 0x12, 1, 5, 0x1A, 1, 5])
        ]);
        // A block that unpacks to less than it says.
        await RefusedAsync(BlockOf("OSMHeader", [0x10, 50, 0x1A, .. Prefixed(Packed([1, 2, 3]))]));
    }

    private static (string, decimal, decimal) Position(SourcePlace place) =>
        (place.CategoryCode, place.Latitude, place.Longitude);

    private static async Task RefusedAsync(byte[] file)
    {
        await using var stream = new MemoryStream(file);
        await Assert.ThrowsAsync<InvalidDataException>(() => OsmPlaceFinder.FindAsync(stream, CancellationToken.None));
    }

    private static byte[] Block(string type, byte[] content) => content.Length == 0
        ? BlockOf(type, [0x0A, 0]) : BlockOf(type, [0x0A, .. Prefixed(content)]);

    private static byte[] BlockOf(string type, byte[] blob)
    {
        byte[] header = [0x0A, .. Prefixed(Encoding.UTF8.GetBytes(type)), 0x18, (byte)blob.Length];
        return [0, 0, 0, (byte)header.Length, .. header, .. blob];
    }

    private static byte[] Prefixed(byte[] part) => [(byte)part.Length, .. part];

    private static byte[] Packed(byte[] content)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionMode.Compress))
        {
            zlib.Write(content);
        }

        return packed.ToArray();
    }
}
