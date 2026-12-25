using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListConnectionRequests: what waits, in the direction asked for, and only for the two people.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListConnectionRequestsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var received = await SentAsync(bikash.Client, asha.Id, "Shall we study together?");
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var newest = await SentAsync(chandra.Client, asha.Id);

        using var first = await RequestsAsync(asha.Client, "?direction=received&limit=1");
        var page = await AccountNamesApi.OkAsync(first);
        var item = Assert.Single(page["items"]!.AsArray())!;
        Assert.Equal(["requestId", "person", "introduction", "sentAt", "expiresAt"],
            item.AsObject().Select(member => member.Key));
        Assert.Equal(newest, item["requestId"]!.GetValue<Guid>());
        Assert.Null(item["introduction"]);
        item = Assert.Single(await ItemsAsync(RequestsAsync(asha.Client,
            "?direction=received&limit=1&cursor=" + page["nextCursor"])))!;
        Assert.Equal(received, item["requestId"]!.GetValue<Guid>());
        Assert.Equal(bikash.Id, item["person"]!["userId"]!.GetValue<Guid>());

        Assert.Empty(await ItemsAsync(RequestsAsync(asha.Client, "?direction=sent")));
        item = Assert.Single(await ItemsAsync(RequestsAsync(bikash.Client, "?direction=sent")))!;
        Assert.Equal(asha.Id, item["person"]!["userId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => RequestsAsync(client));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        await SentAsync(asha.Client, bikash.Id);
        Assert.Empty(await ItemsAsync(RequestsAsync(stranger.Client)));
        Assert.Empty(await ItemsAsync(RequestsAsync(stranger.Client, "?direction=sent")));
        foreach (var query in new[]
                 {
                     "", "?direction=both", "?direction=sent&limit=0", "?direction=sent&cursor=made-up"
                 })
        {
            using var refused = await RequestsAsync(asha.Client, query);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
