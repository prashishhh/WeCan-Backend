using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PlacesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetPlace: one listed place with its source, and saving it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetPlaceTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        using var asha = await api.People.HiddenAsync();
        var checkedAt = api.People.Api.Registration.Clock.GetUtcNow();

        var place = await OpenedAsync(asha.Client, await IdAsync(1));
        Assert.Equal("Himalayan Java", place["card"]!["name"]!.GetValue<string>());
        Assert.Equal("Tridevi Marg, Kathmandu", place["card"]!["address"]!.GetValue<string>());
        Assert.Equal(27.7045m, place["latitude"]!.GetValue<decimal>());
        Assert.Equal(85.3075m, place["longitude"]!.GetValue<decimal>());
        Assert.Equal("Mo-Su 07:00-21:00", place["openingHours"]!.GetValue<string>());
        Assert.Equal(["wifi"], place["facilities"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Equal("https://www.openstreetmap.org/node/1", place["sourceUrl"]!.GetValue<string>());
        Assert.Equal("https://www.openstreetmap.org/copyright", place["credit"]!["url"]!.GetValue<string>());
        Assert.Equal(checkedAt, place["checkedAt"]!.GetValue<DateTimeOffset>(), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ItCanBeSavedWhileItIsListedAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        using var asha = await api.People.HiddenAsync();
        using var bikash = await api.People.HiddenAsync();
        var id = await IdAsync(1);
        await SavedItemsApi.AssertShownAsync("place", id, asha.Client, bikash.Client, OpenedAsync);

        await SafetyApi.DoneAsync(SavedItemsApi.SaveAsync(asha.Client, "place", id));
        var saved = Assert.Single(await ItemsAsync(SavedItemsApi.ListAsync(asha.Client)))!.AsObject();
        Assert.Contains("Himalayan Java", saved.ToJsonString());
        await RefusedAsync(SavedItemsApi.SaveAsync(asha.Client, "place", Guid.NewGuid()), HttpStatusCode.NotFound,
            "not_found");

        await StaffApi.OwnerScalarAsync<Guid>("UPDATE wecan.places SET state = 4 WHERE id = $1 RETURNING id", id);
        var left = Assert.Single(await ItemsAsync(SavedItemsApi.ListAsync(asha.Client))) as JsonObject;
        Assert.DoesNotContain("Himalayan Java", left!.ToJsonString());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        await api.AssertGuardedAsync(client => GetAsync(client, id));
        using var asha = await api.People.HiddenAsync();
        await RefusedAsync(GetAsync(asha.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
        foreach (var state in new[] { 3, 4 })
        {
            await StaffApi.OwnerScalarAsync<Guid>("UPDATE wecan.places SET state = $2 WHERE id = $1 RETURNING id", id,
                (short)state);
            await RefusedAsync(GetAsync(asha.Client, id), HttpStatusCode.NotFound, "not_found");
        }
    }
}
