using System.Net;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.SavedItemsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveSavedItem: only from the caller's own list, also when the item is gone.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveSavedItemTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var saved = new SavedItemsApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (client)
        {
            var place = saved.Places.Add(new ItemCard("Phewa Lake"));
            await DoneAsync(SavedItemsApi.SaveAsync(client, "place", place));

            // The item is hidden and its feature is off, and the person can still remove it.
            saved.Places.Visible.Remove(place);
            saved.Switches.On.Remove(DiscoveryFeature.Places);
            await DoneAsync(RemoveAsync(client, "place", place));
            Assert.Equal(0, await saved.CountAsync(userId));
            await DoneAsync(RemoveAsync(client, "place", place));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var saved = new SavedItemsApi();
        await AssertClosedAsync(saved.Api, client => RemoveAsync(client, "place", Guid.NewGuid()));

        var (asha, _, ashaId) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        var (bikash, _, _) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (asha)
        using (bikash)
        {
            var place = saved.Places.Add(new ItemCard("Phewa Lake"));
            await DoneAsync(SavedItemsApi.SaveAsync(asha, "place", place));
            // Another person's request answers as usual and leaves the list alone.
            await DoneAsync(RemoveAsync(bikash, "place", place));
            Assert.Equal(1, await saved.CountAsync(ashaId));

            using var unknown = await RemoveAsync(asha, "profile", place);
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "not_found");
        }
    }
}
