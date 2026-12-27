using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.FeatureSwitchDeskApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListFeatureSwitches: every switch with whoever changed it last, for managers only.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListFeatureSwitchesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        try
        {
            using (var opened = await SetAsync(manager.Client, "places", isOn: true, reason: "Import checked"))
            {
                await OkAsync(opened);
            }

            var items = await ItemsAsync(manager.Client);
            Assert.Equal(["people", "now", "activities", "communities", "events", "places", "opportunities", "swiping"],
                items.Select(item => item["feature"]!.GetValue<string>()));
            var places = items.Single(item => item["isOn"]!.GetValue<bool>());
            Assert.Equal("places", places["feature"]!.GetValue<string>());
            Assert.Equal("Import checked", places["reason"]!.GetValue<string>());
            Assert.NotNull(places["changedBy"]);

            // An operator closes it on the server. Then no manager is named for that change.
            await CloseAllAsync(api);
            places = (await ItemsAsync(manager.Client)).Single(item => item["feature"]!.GetValue<string>() == "places");
            Assert.False(places["isOn"]!.GetValue<bool>());
            Assert.Null(places["changedBy"]);
            Assert.Null(places["reason"]);
        }
        finally
        {
            await CloseAllAsync(api);
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertManagerOnlyAsync(api, client => GetAsync(client, Switches), sensitive: false);
    }

    private static async Task<List<JsonNode>> ItemsAsync(HttpClient client)
    {
        using var response = await GetAsync(client, Switches);
        return [.. (await OkAsync(response))["items"]!.AsArray().Select(item => item!)];
    }
}
