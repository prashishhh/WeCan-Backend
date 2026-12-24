using System.Net;
using WeCan.Domain.Features.Connections;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeclineConnectionRequest: only by the person who was asked, and silently.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeclineConnectionRequestTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await SentAsync(asha.Client, bikash.Id, "Hello there");
        await people.DispatchAsync();
        await DoneAsync(CloseAsync(bikash.Client, id, "decline"));
        await DoneAsync(CloseAsync(bikash.Client, id, "decline"));
        await people.DispatchAsync();

        // The sender hears nothing, and the request no longer waits on either side.
        Assert.Empty(await ItemsAsync(NotificationsAsync(asha.Client)));
        Assert.Empty(await ItemsAsync(NotificationsAsync(bikash.Client)));
        Assert.Empty(await ItemsAsync(RequestsAsync(asha.Client, "?direction=sent")));
        Assert.Empty(await ItemsAsync(RequestsAsync(bikash.Client)));

        // The words stay 30 days for a report. The decline itself stays, because it counts (C12).
        people.Api.Registration.Clock.Advance(ConnectionRules.KeptAfterClosing);
        Assert.True(await people.CleanUpAsync() >= 1);
        Assert.Equal(1, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.connections WHERE id = $1 AND status = 3 AND introduction IS NULL", id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => CloseAsync(client, Guid.NewGuid(), "decline"));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var id = await SentAsync(asha.Client, bikash.Id);
        foreach (var client in new[] { asha.Client, stranger.Client })
        {
            using var refused = await CloseAsync(client, id, "decline");
            await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
        }

        await ClosedAsync(bikash.Client, id, "accept");
        using var closed = await CloseAsync(bikash.Client, id, "decline");
        await AssertProblemAsync(closed, HttpStatusCode.Conflict, "request_closed");
    }
}
