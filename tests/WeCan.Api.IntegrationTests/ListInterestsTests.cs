using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListInterests: the complete list, in English and Nepali.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListInterestsTests
{
    private const string ListRoute = "/api/v1/discovery/interests";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            using var response = await GetAsync(client, ListRoute);
            var items = (await OkAsync(response))["items"]!.AsArray();

            Assert.Equal(40, items.Count);
            Assert.Contains(items, item => item!["code"]!.GetValue<string>() == "trekking"
                && item["name"]!.GetValue<string>() == "Trekking");
            Assert.All(items, item => Assert.False(string.IsNullOrWhiteSpace(item!["nameNe"]!.GetValue<string>())));
            var names = items.Select(item => item!["name"]!.GetValue<string>()).ToArray();
            Assert.Equal(names.Order(StringComparer.Ordinal), names);
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => GetAsync(client, ListRoute));
    }
}
