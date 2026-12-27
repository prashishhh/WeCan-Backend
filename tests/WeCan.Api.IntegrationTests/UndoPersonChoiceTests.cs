using System.Net;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SwipingApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UndoPersonChoice: a swipe is taken back, and the answer tells nothing.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UndoPersonChoiceTests
{
    private static async Task UndoneAsync(HttpClient client, Guid otherId)
    {
        using var response = await UndoAsync(client, otherId);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SavedAsync(asha.Client, bikash.Id);
        await UndoneAsync(asha.Client, bikash.Id);
        await UndoneAsync(asha.Client, bikash.Id);

        // The wish is gone, so the other swipe finds nobody waiting. Nobody can take back what somebody else chose.
        await SavedAsync(bikash.Client, asha.Id);
        await UndoneAsync(asha.Client, bikash.Id);
        Assert.Equal(1, await KeptAsync(people, asha, bikash));

        // A connection stays, because it belongs to both.
        await ChosenAsync(asha.Client, bikash.Id);
        await UndoneAsync(asha.Client, bikash.Id);
        Assert.Single(await ItemsAsync(ListAsync(asha.Client)));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = SwipingApi.People();
        await AssertClosedAsync(people.Api, client => UndoAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();

        // Somebody unknown gets the answer of everybody else.
        await UndoneAsync(asha.Client, Guid.NewGuid());
        foreach (var feature in new[] { DiscoveryFeature.Swiping, DiscoveryFeature.People })
        {
            people.Switches.On.Remove(feature);
            await RefusedAsync(UndoAsync(asha.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
            people.Switches.On.Add(feature);
        }
    }
}
