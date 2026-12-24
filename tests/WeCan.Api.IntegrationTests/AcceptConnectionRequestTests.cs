using System.Net;
using WeCan.Domain.Features.Connections;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AcceptConnectionRequest: only by the person who was asked, in time, and never past a block.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AcceptConnectionRequestTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await SentAsync(asha.Client, bikash.Id);

        // Hiding does not cancel a request, and a hidden person can still answer one.
        using var hidden = await VisibilityAsync(bikash.Client, visible: false);
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        for (var i = 0; i < 2; i++)
        {
            using var accepted = await CloseAsync(bikash.Client, id, "accept");
            Assert.Equal(id, (await AccountNamesApi.OkAsync(accepted))["connectionId"]!.GetValue<Guid>());
        }

        foreach (var (member, other) in new[] { (asha, bikash), (bikash, asha) })
        {
            Assert.Empty(await ItemsAsync(RequestsAsync(member.Client)));
            var connection = Assert.Single(await ItemsAsync(ListAsync(member.Client)))!;
            Assert.Equal(other.Id, connection["person"]!["userId"]!.GetValue<Guid>());
        }

        using var again = await SendAsync(asha.Client, bikash.Id);
        var connected = await AssertProblemAsync(again, HttpStatusCode.Conflict, "already_connected");
        Assert.Equal(id, connected["connectionId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task ARequestExpiresOnTimeAlthoughCleanupIsLateAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var late = await SentAsync(asha.Client, bikash.Id);
        var inTime = await SentAsync(asha.Client, chandra.Id);
        var clock = people.Api.Registration.Clock;

        clock.Advance(ConnectionRules.Lifetime - TimeSpan.FromSeconds(1));
        using var quick = await people.AgainAsync(chandra);
        await ClosedAsync(quick.Client, inTime, "accept");

        clock.Advance(TimeSpan.FromSeconds(1));
        using var slow = await people.AgainAsync(bikash);
        using var refused = await CloseAsync(slow.Client, late, "accept");
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "request_closed");
        Assert.Empty(await ItemsAsync(RequestsAsync(slow.Client)));

        // It does not stand in the way of a new request either.
        using var again = await people.AgainAsync(asha);
        var next = await SentAsync(again.Client, bikash.Id);
        Assert.Equal((short)ConnectionStatus.Expired, await people.StatusAsync(late));
        Assert.Equal((short)ConnectionStatus.Pending, await people.StatusAsync(next));
    }

    [Fact]
    public async Task ABlockAlwaysWinsAgainstAnAcceptanceAsync()
    {
        await using var people = new ConnectionsApi();
        for (var i = 0; i < 5; i++)
        {
            using var asha = await people.VisibleAsync();
            using var bikash = await people.VisibleAsync();
            var id = await SentAsync(asha.Client, bikash.Id);
            var answers = await Task.WhenAll(CloseAsync(bikash.Client, id, "accept"),
                SafetyApi.BlockAsync(asha.Client, bikash.Id));
            Assert.Equal(HttpStatusCode.NoContent, answers[1].StatusCode);
            Assert.True(await people.StatusAsync(id) is (short)ConnectionStatus.Cancelled
                or (short)ConnectionStatus.Removed);
            Assert.Empty(await ItemsAsync(ListAsync(bikash.Client)));
            Array.ForEach(answers, answer => answer.Dispose());
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => CloseAsync(client, Guid.NewGuid(), "accept"));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var id = await SentAsync(asha.Client, bikash.Id);
        foreach (var client in new[] { asha.Client, stranger.Client })
        {
            using var refused = await CloseAsync(client, id, "accept");
            await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
        }

        // A sender who was suspended meanwhile disappears, and the request cannot be accepted.
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", asha.Id);
        Assert.Empty(await ItemsAsync(RequestsAsync(bikash.Client)));
        using var gone = await CloseAsync(bikash.Client, id, "accept");
        await AssertProblemAsync(gone, HttpStatusCode.NotFound, "not_found");
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", asha.Id);

        await ClosedAsync(asha.Client, id, "cancel");
        using var closed = await CloseAsync(bikash.Client, id, "accept");
        await AssertProblemAsync(closed, HttpStatusCode.Conflict, "request_closed");
        Assert.Empty(await ItemsAsync(ListAsync(bikash.Client)));
    }
}
