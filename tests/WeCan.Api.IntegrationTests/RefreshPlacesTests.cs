using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PlacesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The weekly refresh: new, changed and lost entries, and a source that is down or broken.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RefreshPlacesTests
{
    [Fact]
    public async Task ItAddsChangesAndTakesAwayAsync()
    {
        await using var api = await StartAsync();
        var first = await api.RefreshAsync(Cafe(1, "Attic"), Cafe(2, "Beans"), Cafe(3, "Corner"), Cafe(4, "Delhi café")
            with
        { Latitude = 28.6139m, Longitude = 77.2090m });
        // The extract reaches a little over the border. What lies outside Nepal is left out.
        Assert.Equal((false, 3, 0, 0), (first!.IsRefused, first.Added, first.Changed, first.Missing));
        var (one, two, three) = (await IdAsync(1), await IdAsync(2), await IdAsync(3));

        using var asha = await api.People.HiddenAsync();
        var moved = Cafe(2, "Beans and more") with
        {
            Latitude = 28.2096m,
            Longitude = 83.9560m,
            OpeningHours = null,
            Facilities = []
        };
        var second = await api.RefreshAsync(Cafe(1, "Attic"), moved, Cafe(3, "Corner"), Cafe(5, "Deck"));
        Assert.Equal((false, 1, 1, 0), (second!.IsRefused, second.Added, second.Changed, second.Missing));
        using var again = await api.People.AgainAsync(asha);
        var changed = await OpenedAsync(again.Client, two);
        Assert.Equal("Beans and more", changed["card"]!["name"]!.GetValue<string>());
        Assert.Equal("np-kaski-pokhara", changed["card"]!["area"]!["code"]!.GetValue<string>());
        Assert.Null(changed["openingHours"]);
        Assert.Empty(changed["facilities"]!.AsArray());

        var third = await api.RefreshAsync(moved, Cafe(3, "Corner"), Cafe(5, "Deck"));
        Assert.Equal((0, 0, 1), (third!.Added, third.Changed, third.Missing));
        using var later = await api.People.AgainAsync(asha);
        await RefusedAsync(GetAsync(later.Client, one), HttpStatusCode.NotFound, "not_found");

        // An entry that returns is the same place, so what people saved works again.
        Assert.Equal(0, (await api.RefreshAsync(Cafe(1, "Attic"), moved, Cafe(3, "Corner"), Cafe(5, "Deck")))!.Added);
        using var last = await api.People.AgainAsync(asha);
        Assert.Equal("Attic", (await OpenedAsync(last.Client, one))["card"]!["name"]!.GetValue<string>());
        Assert.Equal(one, await IdAsync(1));
        Assert.NotEqual(one, three);
    }

    [Fact]
    public async Task ItRunsOnceAWeekAsync()
    {
        await using var api = await StartAsync();
        Assert.NotNull(await api.RefreshAsync(Cafe(1)));
        Assert.Null(await api.RunAsync());
        api.People.Api.Registration.Clock.Advance(TimeSpan.FromDays(6));
        Assert.Null(await api.RunAsync());
        api.People.Api.Registration.Clock.Advance(TimeSpan.FromDays(1));
        Assert.NotNull(await api.RunAsync());
    }

    [Fact]
    public async Task AnOutageLeavesThePlacesAndIsTriedAgainAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        api.Source.Failure = new HttpRequestException("down");
        await Assert.ThrowsAsync<HttpRequestException>(() => api.RefreshAsync(Cafe(1)));
        Assert.Equal(3, await LastOutcomeAsync());
        using var asha = await api.People.HiddenAsync();
        Assert.Single(await NamesAsync(asha.Client));

        api.Source.Failure = null;
        Assert.Null(await api.RunAsync());
        api.People.Api.Registration.Clock.Advance(TimeSpan.FromHours(12));
        Assert.NotNull(await api.RunAsync());
        Assert.Equal(1, await LastOutcomeAsync());
    }

    [Fact]
    public async Task AReadingThatLacksFarTooManyChangesNothingAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync([.. Enumerable.Range(1, 10).Select(number => Cafe(number))]);
        Assert.True((await api.RefreshAsync())!.IsRefused);
        var few = await api.RefreshAsync([.. Enumerable.Range(1, 6).Select(number => Cafe(number, "New name"))]);
        Assert.Equal((true, 0, 0, 0), (few!.IsRefused, few.Added, few.Changed, few.Missing));
        using var asha = await api.People.HiddenAsync();
        Assert.Equal(10, (await NamesAsync(asha.Client)).Count(name => name == "Himalayan Java"));

        Assert.Equal(3, (await api.RefreshAsync([.. Enumerable.Range(1, 7).Select(number => Cafe(number))]))!.Missing);
    }

    [Fact]
    public async Task ABannedWordAndAHiddenPlaceStayAwayAsync()
    {
        await using var api = await StartAsync();
        Assert.Equal(1, (await api.RefreshAsync(Cafe(1), Cafe(2, "Muji house")))!.Added);
        var id = await IdAsync(1);
        await StaffApi.OwnerScalarAsync<Guid>("UPDATE wecan.places SET state = 4 WHERE id = $1 RETURNING id", id);
        await api.RefreshAsync(Cafe(1, "Another name"));
        using var asha = await api.People.HiddenAsync();
        Assert.Empty(await NamesAsync(asha.Client));
    }

    private static Task<short> LastOutcomeAsync() => StaffApi.OwnerScalarAsync<short>(
        "SELECT outcome FROM wecan.place_refreshes ORDER BY started_at DESC LIMIT 1");
}
