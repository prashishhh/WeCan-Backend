using System.Net;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveConnection, and the two other ways a connection ends: a block and a deleted account.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveConnectionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await ConnectAsync(asha, bikash);
        await DoneAsync(ConnectionsApi.RemoveAsync(asha.Client, id));
        await DoneAsync(ConnectionsApi.RemoveAsync(bikash.Client, id));
        Assert.Empty(await ItemsAsync(ConnectionsApi.ListAsync(asha.Client)));
        Assert.Empty(await ItemsAsync(ConnectionsApi.ListAsync(bikash.Client)));
        await SentAsync(bikash.Client, asha.Id);
    }

    [Fact]
    public async Task ABlockEndsEverythingBetweenTwoPeopleAndUnblockingRestoresNothingAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var connected = await ConnectAsync(asha, bikash);
        var kept = await ConnectAsync(asha, chandra);
        await people.DispatchAsync();
        Assert.Equal(2, (await ItemsAsync(NotificationsAsync(asha.Client))).Count);

        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        await DoneAsync(UnblockAsync(bikash.Client, asha.Id));
        Assert.Equal((short)ConnectionStatus.Removed, await people.StatusAsync(connected));
        Assert.Equal(kept, Assert.Single(await ItemsAsync(ConnectionsApi.ListAsync(asha.Client)))!["connectionId"]!
            .GetValue<Guid>());
        Assert.Equal(chandra.Id, Assert.Single(await ItemsAsync(NotificationsAsync(asha.Client)))!["actor"]!["userId"]!
            .GetValue<Guid>());

        // A waiting request ends too, together with a notification that was not made yet.
        using var deepa = await people.VisibleAsync();
        await SentAsync(asha.Client, deepa.Id);
        await DoneAsync(BlockAsync(deepa.Client, asha.Id));
        await DoneAsync(UnblockAsync(deepa.Client, asha.Id));
        await people.DispatchAsync();
        Assert.Empty(await ItemsAsync(RequestsAsync(deepa.Client)));
        Assert.Empty(await ItemsAsync(NotificationsAsync(deepa.Client)));
    }

    [Fact]
    public async Task ACompletedDeletionRemovesRequestsConnectionsAndNotificationsAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        await ConnectAsync(asha, bikash);
        await people.DispatchAsync();
        await SentAsync(asha.Client, chandra.Id);
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        // During the 30 days the person is hidden from the list and may come back.
        Assert.Empty(await ItemsAsync(ConnectionsApi.ListAsync(bikash.Client)));

        people.Api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        Assert.True(await AccountDeletionApi.CompleteDueAsync(people.Api.Registration) >= 1);
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.connections WHERE $1 IN (low_id, high_id))
                 + (SELECT count(*) FROM wecan.outbox_events WHERE $1 IN (recipient_id, actor_id))
                 + (SELECT count(*) FROM wecan.notifications WHERE $1 IN (user_id, actor_id))
            """, asha.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => ConnectionsApi.RemoveAsync(client, Guid.NewGuid()));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var id = await ConnectAsync(asha, bikash);
        using var foreign = await ConnectionsApi.RemoveAsync(stranger.Client, id);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        Assert.Equal((short)ConnectionStatus.Accepted, await people.StatusAsync(id));

        // A request that waits is not a connection.
        var waiting = await SentAsync(stranger.Client, asha.Id);
        using var early = await ConnectionsApi.RemoveAsync(asha.Client, waiting);
        await AssertProblemAsync(early, HttpStatusCode.NotFound, "not_found");
    }
}
