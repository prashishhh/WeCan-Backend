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
            Assert.Equal(["type", "id", "savedAt", "available", "title", "areaName", "startsAt", "cover"],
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

            // A closed feature takes its items off the list, and they are back when it opens.
            saved.Switches.On.Remove(DiscoveryFeature.Places);
            Assert.Equal(walk, Assert.Single((await PageAsync(client))["items"]!.AsArray())!["id"]!.GetValue<Guid>());
            saved.Switches.On.Clear();
            Assert.Empty((await PageAsync(client))["items"]!.AsArray());
            saved.Switches.On.Add(DiscoveryFeature.Places);
            Assert.Equal(2, (await PageAsync(client))["items"]!.AsArray().Count);
        }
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

            foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=made-up" })
            {
                using var refused = await SavedItemsApi.ListAsync(asha, query);
                await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            }
        }
    }
}
