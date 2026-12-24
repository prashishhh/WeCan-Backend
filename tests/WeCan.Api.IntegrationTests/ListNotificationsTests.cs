using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WeCan.Api.Features.Discovery.CleanUpDiscovery;
using WeCan.Api.Features.Notifications.DispatchEvents;
using WeCan.Domain.Features.Notifications;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListNotifications: each event once, for the right person, without the text of anything.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListNotificationsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await SentAsync(asha.Client, bikash.Id, "A private hello");
        // Several servers at once make one notification.
        await Task.WhenAll(people.DispatchAsync(), people.DispatchAsync(), people.DispatchAsync());
        await people.DispatchAsync();

        using var response = await NotificationsAsync(bikash.Client);
        Assert.DoesNotContain("private hello", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var list = await AccountNamesApi.OkAsync(response);
        Assert.Equal(1, list["unreadCount"]!.GetValue<int>());
        var item = Assert.Single(list["items"]!.AsArray())!;
        Assert.Equal(["notificationId", "type", "actor", "subjectId", "createdAt", "read"],
            item.AsObject().Select(member => member.Key));
        Assert.Equal("connection_requested", item["type"]!.GetValue<string>());
        Assert.Equal(asha.Id, item["actor"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(id, item["subjectId"]!.GetValue<Guid>());
        Assert.False(item["read"]!.GetValue<bool>());

        // An answer tells the sender, and the question leaves the list of the person who answered.
        await ClosedAsync(bikash.Client, id, "accept");
        await people.DispatchAsync();
        Assert.Empty(await ItemsAsync(NotificationsAsync(bikash.Client)));
        item = Assert.Single(await ItemsAsync(NotificationsAsync(asha.Client)))!;
        Assert.Equal("connection_accepted", item["type"]!.GetValue<string>());
        Assert.Equal(bikash.Id, item["actor"]!["userId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task TheListHasPagesAndForgetsAfterNinetyDaysAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        for (var i = 0; i < 3; i++)
        {
            using var other = await people.VisibleAsync();
            await SentAsync(other.Client, asha.Id);
        }

        await people.DispatchAsync();
        using var first = await NotificationsAsync(asha.Client, "?limit=2");
        var page = await AccountNamesApi.OkAsync(first);
        Assert.Equal(2, page["items"]!.AsArray().Count);
        using var second = await NotificationsAsync(asha.Client, "?limit=2&cursor=" + page["nextCursor"]);
        var last = await AccountNamesApi.OkAsync(second);
        Assert.Single(last["items"]!.AsArray());
        Assert.Equal(3, last["unreadCount"]!.GetValue<int>());

        // The background services run the same work.
        var services = people.Api.Registration.Host.Services.GetRequiredService<IServiceScopeFactory>();
        using var cleanup = new DiscoveryCleanupService(services, NullLogger<DiscoveryCleanupService>.Instance);
        using var dispatch =
            new NotificationDispatchService(services, NullLogger<NotificationDispatchService>.Instance);
        people.Api.Registration.Clock.Advance(NotificationRules.KeptFor + TimeSpan.FromMinutes(1));
        await cleanup.RunOnceAsync(CancellationToken.None);
        Assert.True(await dispatch.RunOnceAsync(CancellationToken.None));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.notifications WHERE user_id = $1", asha.Id));
        Assert.Equal(3, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.connections WHERE $1 IN (low_id, high_id) AND status = 5", asha.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => NotificationsAsync(client));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SentAsync(asha.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Empty(await ItemsAsync(NotificationsAsync(asha.Client)));

        // Someone who was suspended leaves the list and the count.
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", asha.Id);
        using var response = await NotificationsAsync(bikash.Client);
        var list = await AccountNamesApi.OkAsync(response);
        Assert.Empty(list["items"]!.AsArray());
        Assert.Equal(0, list["unreadCount"]!.GetValue<int>());

        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=made-up" })
        {
            using var refused = await NotificationsAsync(bikash.Client, query);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
