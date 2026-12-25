using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListOpportunityCategories: the six kinds of listings that the requirements allow.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListOpportunityCategoriesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.HiddenAsync();
        var items = await ItemsAsync(ListAsync(asha.Client));
        Assert.Equal(6, items.Count);
        Assert.Contains(items, item => item!["code"]!.GetValue<string>() == "volunteering"
            && item["name"]!.GetValue<string>() == "Volunteering" && item["nameNe"]!.GetValue<string>() == "स्वयंसेवा");
        var names = items.Select(item => item!["name"]!.GetValue<string>()).ToArray();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await OpportunitiesApi.AssertGuardedAsync(people, ListAsync);
    }

    private static Task<HttpResponseMessage> ListAsync(HttpClient client) =>
        DiscoveryProfileApi.GetAsync(client, $"{OpportunitiesApi.Opportunities}/categories");
}
