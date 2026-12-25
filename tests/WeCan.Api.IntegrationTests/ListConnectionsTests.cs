using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListConnections: the caller's own, in pages, without people who are not active.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListConnectionsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        var others = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            using var other = await people.VisibleAsync();
            await ConnectAsync(asha, other);
            others.Insert(0, other.Id);
            people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        using var first = await ListAsync(asha.Client, "?limit=2");
        var page = await AccountNamesApi.OkAsync(first);
        var items = page["items"]!.AsArray();
        Assert.Equal(others[..2], items.Select(item => item!["person"]!["userId"]!.GetValue<Guid>()));
        Assert.Equal(["connectionId", "person", "conversationId", "connectedAt"],
            items[0]!.AsObject().Select(member => member.Key));
        Assert.Equal(["userId", "displayName", "username", "photo"],
            items[0]!["person"]!.AsObject().Select(member => member.Key));
        Assert.StartsWith("https://photos.wecan.test/", items[0]!["person"]!["photo"]!["small"]!.GetValue<string>(),
            StringComparison.Ordinal);
        var rest = await ItemsAsync(ListAsync(asha.Client, "?limit=2&cursor=" + page["nextCursor"]));
        Assert.Equal(others[2], Assert.Single(rest)!["person"]!["userId"]!.GetValue<Guid>());

        // A deactivated person is left out, and is back when their account is.
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", others[0]);
        Assert.Equal(2, (await ItemsAsync(ListAsync(asha.Client))).Count);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", others[0]);
        Assert.Equal(3, (await ItemsAsync(ListAsync(asha.Client))).Count);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => ListAsync(client));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        await ConnectAsync(asha, bikash);
        Assert.Empty(await ItemsAsync(ListAsync(stranger.Client)));
        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=made-up" })
        {
            using var refused = await ListAsync(asha.Client, query);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
