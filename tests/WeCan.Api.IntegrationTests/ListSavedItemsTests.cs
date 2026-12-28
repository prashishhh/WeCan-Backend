using System.Net;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.SavedItemsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListSavedItems: every item is checked again, and what is gone says nothing about why.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListSavedItemsTests
{
    private static async Task<JsonObject> PageAsync(HttpClient client, string query = "")
    {
        using var response = await SavedItemsApi.ListAsync(client, query);
        return await OkAsync(response);
    }

    [Fact]
    public async Task SuccessAsync()
    {
        await using var saved = new SavedItemsApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (client)
        {
            var start = new DateTimeOffset(2027, 1, 9, 4, 15, 0, TimeSpan.Zero);
            var lake = saved.Places.Add(new ItemCard("Phewa Lake", "Pokhara"));
            var walk = saved.Events.Add(new ItemCard("Morning walk", "Pokhara", start));
            var cafe = saved.Places.Add(new ItemCard("Quiet café"));
            foreach (var (type, id) in new[] { ("place", lake), ("event", walk), ("place", cafe) })
            {
                await DoneAsync(SavedItemsApi.SaveAsync(client, type, id));
                saved.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
            }

            saved.Places.Visible.Remove(cafe);
            var first = await PageAsync(client, "?limit=2");
            var items = first["items"]!.AsArray();
            Assert.Equal(["type", "id", "savedAt", "available", "title", "areaName", "startsAt", "cover",
                "category", "host"],
                items[0]!.AsObject().Select(member => member.Key));
            Assert.Equal(cafe, items[0]!["id"]!.GetValue<Guid>());
            Assert.False(items[0]!["available"]!.GetValue<bool>());
            Assert.Null(items[0]!["title"]);
            Assert.Equal("event", items[1]!["type"]!.GetValue<string>());
            Assert.True(items[1]!["available"]!.GetValue<bool>());
            Assert.Equal("Morning walk", items[1]!["title"]!.GetValue<string>());
            Assert.Equal("Pokhara", items[1]!["areaName"]!.GetValue<string>());
            Assert.Equal(start, items[1]!["startsAt"]!.GetValue<DateTimeOffset>());

            var last = await PageAsync(client, "?limit=2&cursor=" + first["nextCursor"]!.GetValue<string>());
            Assert.Equal(lake, Assert.Single(last["items"]!.AsArray())!["id"]!.GetValue<Guid>());
            Assert.Null(last["nextCursor"]);

            // One type alone has pages of its own.
            var places = await PageAsync(client, "?type=place&limit=1");
            Assert.Equal(cafe, Assert.Single(places["items"]!.AsArray())!["id"]!.GetValue<Guid>());
            places = await PageAsync(client, "?type=place&limit=1&cursor=" + places["nextCursor"]);
            Assert.Equal(lake, Assert.Single(places["items"]!.AsArray())!["id"]!.GetValue<Guid>());
            Assert.Null(places["nextCursor"]);
            Assert.Empty((await PageAsync(client, "?type=opportunity"))["items"]!.AsArray());

            // A closed feature takes its items off the list, and they are back when it opens.
            saved.Switches.On.Remove(DiscoveryFeature.Places);
            Assert.Empty((await PageAsync(client, "?type=place"))["items"]!.AsArray());
            Assert.Equal(walk, Assert.Single((await PageAsync(client))["items"]!.AsArray())!["id"]!.GetValue<Guid>());
            saved.Switches.On.Clear();
            Assert.Empty((await PageAsync(client))["items"]!.AsArray());
            saved.Switches.On.Add(DiscoveryFeature.Places);
            Assert.Equal(2, (await PageAsync(client))["items"]!.AsArray().Count);
        }
    }

    [Fact]
    public async Task AnItemLooksAsItsCardDoesAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var tea = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Tea"));
        var talk = await EventsApi.PublishedAsync(people, asha.Client, ("title", "Talk"));
        var walkers = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client, ("name", "Walkers"));
        var book = await OpportunitiesApi.PublishedAsync(people, asha.Client, ("title", "Book"));
        await ActivitiesApi.JoinedAsync(bikash.Client, tea);
        foreach (var (type, id) in new[]
            { ("activity", tea), ("event", talk), ("community", walkers), ("opportunity", book) })
        {
            await DoneAsync(SavedItemsApi.SaveAsync(bikash.Client, type, id));
        }

        // Nobody is sent a cover before staff approved it.
        var cover = await CoversApi.SentAsync(asha.Client, CoversApi.EventCover(talk));
        Assert.Null((await OnlyAsync("event"))["cover"]);
        await CoversApi.ApproveAsync(staff, cover);
        Assert.NotNull((await OnlyAsync("event"))["cover"]!["small"]);

        var opened = new Dictionary<string, JsonObject>
        {
            ["activity"] = await ActivitiesApi.OpenedAsync(bikash.Client, tea),
            ["event"] = await EventsApi.OpenedAsync(bikash.Client, talk),
            ["community"] = await CommunitiesApi.OpenedAsync(bikash.Client, walkers),
            ["opportunity"] = await OpportunitiesApi.OpenedAsync(bikash.Client, book)
        };
        foreach (var (type, page) in opened)
        {
            var item = await OnlyAsync(type);
            Assert.NotNull(item["category"]!["nameNe"]);
            Assert.True(JsonNode.DeepEquals(page["card"]!["category"], item["category"]), type);
            Assert.Equal(type == "activity", item["host"] is not null);
        }

        var host = (await OnlyAsync("activity"))["host"]!;
        Assert.Equal(["userId", "displayName", "username", "photo"], host.AsObject().Select(member => member.Key));
        Assert.Equal(asha.Id, host["userId"]!.GetValue<Guid>());
        Assert.NotNull(host["photo"]!["small"]);

        // After a block the plan they share keeps the name of the host only, as its card does.
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        host = (await OnlyAsync("activity"))["host"]!;
        Assert.NotNull(host["displayName"]);
        Assert.Null(host["username"]);
        Assert.Null(host["photo"]);
        var gone = await OnlyAsync("event");
        Assert.False(gone["available"]!.GetValue<bool>());
        Assert.All(gone.Skip(4), member => Assert.Null(member.Value));

        async Task<JsonObject> OnlyAsync(string type) => Assert.Single(
            (await PageAsync(bikash.Client, "?type=" + type))["items"]!.AsArray())!.AsObject();
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var saved = new SavedItemsApi();
        await AssertClosedAsync(saved.Api, client => SavedItemsApi.ListAsync(client));

        var (asha, _, _) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        var (bikash, _, _) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (asha)
        using (bikash)
        {
            await DoneAsync(SavedItemsApi.SaveAsync(asha, "place", saved.Places.Add(new ItemCard("One"))));
            await DoneAsync(SavedItemsApi.SaveAsync(asha, "place", saved.Places.Add(new ItemCard("Two"))));
            var cursor = (await PageAsync(asha, "?limit=1"))["nextCursor"]!.GetValue<string>();
            Assert.Empty((await PageAsync(bikash))["items"]!.AsArray());
            Assert.Empty((await PageAsync(bikash, "?cursor=" + cursor))["items"]!.AsArray());

            foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=made-up", "?type=profile", "?type=Place" })
            {
                using var refused = await SavedItemsApi.ListAsync(asha, query);
                await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            }
        }
    }
}
