using System.Net;
using WeCan.Domain.Features.Connections;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CancelConnectionRequest: only by the sender, and it leaves no trace for the other person.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CancelConnectionRequestTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await SentAsync(asha.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Single(await ItemsAsync(NotificationsAsync(bikash.Client)));

        await DoneAsync(CloseAsync(asha.Client, id, "cancel"));
        await DoneAsync(CloseAsync(asha.Client, id, "cancel"));
        await people.DispatchAsync();
        Assert.Empty(await ItemsAsync(NotificationsAsync(bikash.Client)));
        Assert.Empty(await ItemsAsync(RequestsAsync(bikash.Client)));

        // A cancelled request does not stop the other person from asking.
        await SentAsync(bikash.Client, asha.Id);

        people.Api.Registration.Clock.Advance(ConnectionRules.KeptAfterClosing);
        await people.CleanUpAsync();
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.connections WHERE id = $1", id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => CloseAsync(client, Guid.NewGuid(), "cancel"));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var id = await SentAsync(asha.Client, bikash.Id);
        foreach (var client in new[] { bikash.Client, stranger.Client })
        {
            using var refused = await CloseAsync(client, id, "cancel");
            await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
        }

        await ClosedAsync(bikash.Client, id, "accept");
        using var closed = await CloseAsync(asha.Client, id, "cancel");
        await AssertProblemAsync(closed, HttpStatusCode.Conflict, "request_closed");
        Assert.Equal((short)ConnectionStatus.Accepted, await people.StatusAsync(id));
    }
}
