using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PlacesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BrowsePlaces: the listed places by name, filtered by area and category.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowsePlacesTests
{
    private const string Kathmandu = "np-kathmandu-kathmandu";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1, "Beans"), Cafe(2, "Attic"), Cafe(3, "Attic"),
            Cafe(4, "City library") with { CategoryCode = "library", Address = null },
            Cafe(5, "Lakeside") with { Latitude = 28.2096m, Longitude = 83.9560m });
        // Looking around needs no setup (decision C5).
        using var newcomer = await api.People.HiddenAsync();

        Assert.Equal(["Attic", "Attic", "Beans", "City library", "Lakeside"], await NamesAsync(newcomer.Client));
        Assert.Equal(["Attic", "Attic", "Beans", "City library"],
            await NamesAsync(newcomer.Client, $"?area={Kathmandu}"));
        Assert.Equal(["City library"], await NamesAsync(newcomer.Client, $"?area={Kathmandu}&category=library"));
        Assert.Equal(["Lakeside"], await NamesAsync(newcomer.Client, "?area=np-kaski-pokhara&category=cafe&category=park"));
        Assert.Empty(await NamesAsync(newcomer.Client, "?category=viewpoint"));

        // Every place comes once, also where two share a name.
        var (seen, query) = (new List<Guid>(), "?limit=2");
        while (true)
        {
            using var response = await BrowseAsync(newcomer.Client, query);
            var page = await AccountNamesApi.OkAsync(response);
            Assert.Equal("© OpenStreetMap contributors", page["credit"]!["text"]!.GetValue<string>());
            seen.AddRange(page["items"]!.AsArray().Select(item => item!["placeId"]!.GetValue<Guid>()));
            if (page["nextCursor"]?.GetValue<string>() is not { } cursor)
            {
                break;
            }

            query = $"?limit=2&cursor={cursor}";
        }

        Assert.Equal(5, seen.Count);
        Assert.Equal(5, seen.Distinct().Count());

        var library = Assert.Single(await ItemsAsync(BrowseAsync(newcomer.Client, "?category=library")))!;
        Assert.Null(library["address"]);
        Assert.Equal(Kathmandu, library["area"]!["code"]!.GetValue<string>());
        Assert.Equal("library", library["category"]!["code"]!.GetValue<string>());
        Assert.Equal("openstreetmap", library["source"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await api.AssertGuardedAsync(client => BrowseAsync(client));
        using var newcomer = await api.People.HiddenAsync();
        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=x", "?category=A!", "?area=A!" })
        {
            await RefusedAsync(BrowseAsync(newcomer.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
