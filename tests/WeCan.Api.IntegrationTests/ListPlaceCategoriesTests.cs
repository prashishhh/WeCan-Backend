using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListPlaceCategories: what the list of places can be narrowed to.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListPlaceCategoriesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = await PlacesApi.StartAsync();
        using var asha = await api.People.HiddenAsync();
        var items = await ItemsAsync(ListAsync(asha.Client));
        Assert.Equal(12, items.Count);
        Assert.Contains(items, item => item!["code"]!.GetValue<string>() == "cafe"
            && item["name"]!.GetValue<string>() == "Cafés" && item["nameNe"]!.GetValue<string>() == "क्याफे");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await PlacesApi.StartAsync();
        await api.AssertGuardedAsync(client => ListAsync(client));
    }

    private static Task<HttpResponseMessage> ListAsync(HttpClient client) =>
        client.GetAsync(new Uri($"{PlacesApi.Places}/categories", UriKind.Relative));
}
