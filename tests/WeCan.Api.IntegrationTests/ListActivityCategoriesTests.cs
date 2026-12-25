using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListActivityCategories: the complete list, in English and Nepali.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListActivityCategoriesTests
{
    private const string ListRoute = "/api/v1/discovery/categories";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            using var response = await GetAsync(client, ListRoute);
            var items = (await OkAsync(response))["items"]!.AsArray();

            Assert.Equal(15, items.Count);
            Assert.Contains(items, item => item!["code"]!.GetValue<string>() == "hiking-and-trekking"
                && item["name"]!.GetValue<string>() == "Hiking and trekking");
            Assert.All(items, item => Assert.False(string.IsNullOrWhiteSpace(item!["nameNe"]!.GetValue<string>())));
            var names = items.Select(item => item!["name"]!.GetValue<string>()).ToArray();
            Assert.Equal("Something else", names[^1]);
            Assert.Equal(names[..^1].Order(StringComparer.Ordinal), names[..^1]);
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => GetAsync(client, ListRoute));
    }
}
