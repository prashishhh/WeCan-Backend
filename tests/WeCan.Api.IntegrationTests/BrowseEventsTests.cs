using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BrowseEvents: coming public events, filtered, the soonest first.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowseEventsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var start = people.Api.Registration.Clock.GetUtcNow();
        const string Area = "np-mustang-lomanthang";
        var later = await PublishedAsync(people, asha.Client, ("areaCode", Area), ("startsAt", start.AddDays(4)),
            ("endsAt", start.AddDays(5)));
        var soon = await PublishedAsync(people, asha.Client, ("areaCode", Area), ("category", "music"));
        await DraftedAsync(people, asha.Client, ("areaCode", Area));

        Assert.Equal([soon, later], await SeenAsync(bikash.Client, $"?area={Area}"));
        Assert.Equal([soon], await SeenAsync(bikash.Client, $"?area={Area}&category=music&category=sports"));
        var third = Uri.EscapeDataString(start.AddDays(3).ToString("O"));
        Assert.Equal([later], await SeenAsync(bikash.Client, $"?area={Area}&from={third}"));
        Assert.Equal([soon], await SeenAsync(bikash.Client, $"?area={Area}&to={third}"));

        using var first = await BrowseAsync(bikash.Client, $"?area={Area}&limit=1");
        var page = await AccountNamesApi.OkAsync(first);
        Assert.Equal(soon, page["items"]![0]!["eventId"]!.GetValue<Guid>());
        Assert.DoesNotContain(Link, page.ToJsonString());
        Assert.Equal([later], await SeenAsync(bikash.Client,
            $"?area={Area}&limit=1&cursor={page["nextCursor"]!.GetValue<string>()}"));
    }

    [Fact]
    public async Task AFullOneStaysAndAStartedOrCancelledOneLeavesAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        const string Area = "np-mustang-thasang";
        var id = await PublishedAsync(people, asha.Client, ("areaCode", Area), ("capacity", 1));
        await DoneAsync(RegisterAsync(bikash.Client, id));
        var card = Assert.Single(await ItemsAsync(BrowseAsync(bikash.Client, $"?area={Area}")))!;
        Assert.Equal(1, card["registered"]!.GetValue<int>());
        Assert.Equal("registered", card["mine"]!.GetValue<string>());
        var cancelled = await PublishedAsync(people, asha.Client, ("areaCode", Area));
        await DoneAsync(ActAsync(asha.Client, cancelled, "cancel"));
        Assert.Equal([id], await SeenAsync(bikash.Client, $"?area={Area}"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        using var again = await people.AgainAsync(bikash);
        Assert.Empty(await SeenAsync(again.Client, $"?area={Area}"));
    }

    [Fact]
    public async Task ABlockHidesItBothWaysAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        const string Area = "np-manang-chame";
        await PublishedAsync(people, asha.Client, ("areaCode", Area));
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await DoneAsync(BlockAsync(chandra.Client, asha.Id));
        Assert.Empty(await SeenAsync(bikash.Client, $"?area={Area}"));
        Assert.Empty(await SeenAsync(chandra.Client, $"?area={Area}"));
        Assert.Single(await SeenAsync(asha.Client, $"?area={Area}"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => BrowseAsync(client));
        using var newcomer = await people.HiddenAsync();
        Assert.NotNull(await SeenAsync(newcomer.Client));
        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=x", "?category=A!", "?area=A!",
            "?from=2027-01-05T00:00:00Z&to=2027-01-04T00:00:00Z" })
        {
            await RefusedAsync(BrowseAsync(newcomer.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
