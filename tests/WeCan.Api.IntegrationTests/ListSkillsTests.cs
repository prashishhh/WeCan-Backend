using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListSkills: what a listing can look for.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListSkillsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.HiddenAsync();
        var items = await ItemsAsync(ListAsync(asha.Client));
        Assert.Equal(40, items.Count);
        Assert.Contains(items, item => item!["code"]!.GetValue<string>() == "photography"
            && item["name"]!.GetValue<string>() == "Photography" && item["nameNe"]!.GetValue<string>() == "फोटोग्राफी");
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
        DiscoveryProfileApi.GetAsync(client, $"{OpportunitiesApi.Opportunities}/skills");
}
