using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WeCan.Api.Features.Discovery.CleanUpDiscovery;
using WeCan.Api.Features.Notifications.DispatchEvents;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Notifications;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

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
        Assert.Equal(["notificationId", "type", "actor", "subjectId", "createdAt", "read", "subject", "changes"],
            item.AsObject().Select(member => member.Key));
        Assert.Equal("connection_requested", item["type"]!.GetValue<string>());
        Assert.Equal(asha.Id, item["actor"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(id, item["subjectId"]!.GetValue<Guid>());
        Assert.Null(item["subject"]);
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
    public async Task APersonIsShownAsInPeopleAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SentAsync(asha.Client, bikash.Id);
        await people.DispatchAsync();
        var actor = await ActorAsync();
        Assert.Equal(["userId", "displayName", "photo"], actor.Select(member => member.Key));
        var approved = Address(actor);

        // A photo that waits for staff is sent to nobody. The approved one stays until then.
        var old = Assert.Single(PhotosApi.Ids(await PhotosApi.ListAsync(asha.Client)));
        await PhotosApi.UploadedAsync(asha.Client, old);
        Assert.Equal(approved, Address(await ActorAsync()));

        // Somebody who hides keeps the name only, and shows the photo again when they are back.
        using (await VisibilityAsync(asha.Client, false))
        {
            actor = await ActorAsync();
        }

        Assert.NotNull(actor["displayName"]);
        Assert.Null(actor["photo"]);
        await AppearAsync(asha.Client);
        Assert.Equal(approved, Address(await ActorAsync()));

        // Without an approved photo nothing is sent, and after a block nothing is left.
        await StaffApi.OwnerScalarAsync<Guid>(
            "UPDATE wecan.media_files SET state = 1 WHERE id = $1 RETURNING id", old);
        Assert.Null((await ActorAsync())["photo"]);
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        Assert.Empty(await ItemsAsync(NotificationsAsync(bikash.Client)));

        async Task<JsonObject> ActorAsync() =>
            Assert.Single(await ItemsAsync(NotificationsAsync(bikash.Client)))!["actor"]!.AsObject();

        static string Address(JsonObject actor) =>
            new Uri(actor["photo"]!["small"]!.GetValue<string>()).GetLeftPart(UriPartial.Path);
    }

    [Fact]
    public async Task ASubjectIsNamedWhileItMayBeSeenAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var walk = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Walk"), ("joining", "approval"));
        var talk = await EventsApi.PublishedAsync(people, asha.Client, ("title", "Talk"));
        var walkers = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client, ("name", "Walkers"));
        var book = await OpportunitiesApi.PublishedAsync(people, asha.Client, ("title", "Book"));
        await ActivitiesApi.JoinedAsync(bikash.Client, walk);
        await CommunitiesApi.JoinedAsync(bikash.Client, walkers);
        await OpportunitiesApi.AppliedAsync(bikash.Client, book);
        var post = await CommunityPostsApi.SavedAsync(CommunityPostsApi.PostAsync(asha.Client, walkers));
        await CommunityPostsApi.SavedAsync(CommunityPostsApi.ReplyAsync(bikash.Client, post, "A private word"));
        await DoneAsync(ActivitiesApi.DecideAsync(asha.Client, walk, bikash.Id, "decline"));
        await DoneAsync(EventsApi.RegisterAsync(bikash.Client, talk));

        AssertNamed(await SubjectsAsync(asha.Client), "application_received", "opportunity", book, "Book");
        AssertNamed(await SubjectsAsync(bikash.Client), "activity_declined", "activity", walk, "Walk");
        AssertNamed(await SubjectsAsync(bikash.Client), "event_registered", "event", talk, "Talk");

        // A reply opens its post, and its community gives the name. The words of both stay where they are.
        var replied = (await ItemsAsync(NotificationsAsync(asha.Client)))
            .Single(item => item!["type"]!.GetValue<string>() == "community_replied")!;
        Assert.Equal(post, replied["subjectId"]!.GetValue<Guid>());
        Assert.Equal(["type", "id", "title"], replied["subject"]!.AsObject().Select(member => member.Key));
        AssertNamed(await SubjectsAsync(asha.Client), "community_replied", "community", walkers, "Walkers");
        Assert.DoesNotContain("private word", replied.ToJsonString(), StringComparison.Ordinal);

        // Bikash loses the plan when it is no longer open to others, and its host does not.
        await DoneAsync(ActivitiesApi.ActAsync(asha.Client, walk, "cancel"));
        Assert.Null((await SubjectsAsync(bikash.Client))["activity_declined"]);

        // Whoever has a seat still reads which event was cancelled, until staff remove it.
        await DoneAsync(EventsApi.ActAsync(asha.Client, talk, "cancel"));
        AssertNamed(await SubjectsAsync(bikash.Client), "event_cancelled", "event", talk, "Talk");
        await StaffApi.OwnerScalarAsync<Guid>(
            "UPDATE wecan.events SET removed_at = now() WHERE id = $1 RETURNING id", talk);
        Assert.Null((await SubjectsAsync(bikash.Client))["event_cancelled"]);

        // A feature that is switched off shows nothing, here neither.
        people.Switches.On.Remove(DiscoveryFeature.Communities);
        Assert.Null((await SubjectsAsync(asha.Client))["community_replied"]);
        Assert.NotNull((await SubjectsAsync(asha.Client))["application_received"]);

        async Task<Dictionary<string, JsonNode?>> SubjectsAsync(HttpClient client)
        {
            await people.DispatchAsync();
            return (await ItemsAsync(NotificationsAsync(client)))
                .ToDictionary(item => item!["type"]!.GetValue<string>(), item => item!["subject"]);
        }

        static void AssertNamed(Dictionary<string, JsonNode?> subjects, string kind, string type, Guid id, string title)
        {
            var subject = subjects[kind]!;
            Assert.Equal((type, id, title), (subject["type"]!.GetValue<string>(), subject["id"]!.GetValue<Guid>(),
                subject["title"]!.GetValue<string>()));
        }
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
