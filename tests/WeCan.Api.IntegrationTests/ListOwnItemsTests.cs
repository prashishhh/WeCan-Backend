using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListOwnItems: everybody finds their own part in things, and nobody else's.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListOwnItemsTests
{
    private const string Past = "&when=past";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var start = people.Api.Registration.Clock.GetUtcNow().AddDays(1);

        var walk = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Walk"), ("joining", "approval"),
            ("startsAt", start.AddHours(2)), ("endsAt", start.AddHours(3)));
        var tea = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Tea"), ("startsAt", start),
            ("endsAt", start.AddHours(1)));
        await ActivitiesApi.DraftedAsync(people, asha.Client, ("title", "Idea"), ("startsAt", start.AddHours(1)),
            ("endsAt", start.AddHours(2)));
        var dropped = await ActivitiesApi.DraftedAsync(people, asha.Client, ("title", "Dropped"));
        await DoneAsync(ActivitiesApi.ActAsync(asha.Client, dropped, "cancel"));
        Assert.Equal("pending", await ActivitiesApi.JoinedAsync(bikash.Client, walk));
        Assert.Equal("accepted", await ActivitiesApi.JoinedAsync(bikash.Client, tea));
        await ConnectAsync(asha, chandra);
        await DoneAsync(ActivitiesApi.InviteAsync(asha.Client, walk, chandra.Id));

        Assert.Equal(["Tea: published, host, 0", "Idea: draft, host, -", "Walk: published, host, 1"],
            await LinesAsync(asha.Client, "activity"));
        Assert.Equal(["Tea: published, accepted, -", "Walk: published, pending, -"],
            await LinesAsync(bikash.Client, "activity"));
        Assert.Equal(["Walk: published, invited, -"], await LinesAsync(chandra.Client, "activity"));
        Assert.Empty(await ItemsAsync(asha.Client, "activity", Past));

        using (var response = await MineAsync(asha.Client, "?type=activity&when=current&limit=2"))
        {
            var page = await AccountNamesApi.OkAsync(response);
            var first = page["items"]!.AsArray()[0]!.AsObject();
            Assert.Equal(["id", "title", "area", "startsAt", "endsAt", "timeZone", "status", "mine", "waiting",
                "opportunityId", "host", "organizer", "cover", "going", "capacity", "conversationId",
                "members", "newPosts", "publisher", "category"],
                first.Select(member => member.Key));
            Assert.Equal(tea, first["id"]!.GetValue<Guid>());
            Assert.Equal("np-kaski-pokhara", first["area"]!["code"]!.GetValue<string>());
            Assert.Equal(start, first["startsAt"]!.GetValue<DateTimeOffset>());
            Assert.Equal("Asia/Kathmandu", first["timeZone"]!.GetValue<string>());
            Assert.Null(first["opportunityId"]);
            Assert.Equal(["Walk: published, host, 1"],
                await LinesAsync(asha.Client, "activity", $"&limit=2&cursor={page["nextCursor"]}"));
        }

        // The time counts at once, and the request that nobody answered is gone with the plan.
        people.Api.Registration.Clock.Advance(TimeSpan.FromHours(28));
        using var later = await people.AgainAsync(asha);
        using var guest = await people.AgainAsync(bikash);
        Assert.Equal(["Idea: draft, host, -"], await LinesAsync(later.Client, "activity"));
        Assert.Equal(["Walk: completed, host, -", "Tea: completed, host, -"],
            await LinesAsync(later.Client, "activity", Past));
        Assert.Equal(["Tea: completed, accepted, -"], await LinesAsync(guest.Client, "activity", Past));
        Assert.Empty(await ItemsAsync(guest.Client, "activity"));
        await ActivitiesApi.KeepTimeAsync(people);
        Assert.Equal(["Walk: completed, host, -", "Tea: completed, host, -"],
            await LinesAsync(later.Client, "activity", Past));
    }

    [Fact]
    public async Task EventsShowTheOrganizerAndTheRegisteredAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var held = await EventsApi.PublishedAsync(people, asha.Client, ("title", "Clean-up"));
        await EventsApi.DraftedAsync(people, asha.Client, ("title", "Idea"));
        var given = await EventsApi.PublishedAsync(people, asha.Client, ("title", "Talk"));
        await DoneAsync(EventsApi.RegisterAsync(bikash.Client, held));
        await DoneAsync(EventsApi.RegisterAsync(bikash.Client, given));
        await DoneAsync(EventsApi.UnregisterAsync(bikash.Client, given));
        Assert.Equal(["Clean-up: published, registered, -"], await LinesAsync(bikash.Client, "event"));
        Assert.Equal(["Clean-up: published, organizer, -", "Idea: draft, organizer, -",
            "Talk: published, organizer, -"], (await LinesAsync(asha.Client, "event")).Order());

        await DoneAsync(EventsApi.ActAsync(asha.Client, held, "cancel"));
        Assert.Equal(["Clean-up: cancelled, registered, -"], await LinesAsync(bikash.Client, "event", Past));
        Assert.Equal(["Clean-up: cancelled, organizer, -"], await LinesAsync(asha.Client, "event", Past));
        Assert.Empty(await ItemsAsync(bikash.Client, "event"));
    }

    [Fact]
    public async Task CommunitiesShowTheRoleOrTheRequestAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var walkers = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client, ("name", "Walkers"),
            ("joining", "approval"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await CommunitiesApi.DraftedAsync(bikash.Client, ("name", "Idea"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal("pending", await CommunitiesApi.JoinedAsync(bikash.Client, walkers));
        await ConnectAsync(asha, chandra);
        await DoneAsync(CommunitiesApi.InviteAsync(asha.Client, walkers, chandra.Id));

        Assert.Equal(["Walkers: active, owner, 1"], await LinesAsync(asha.Client, "community"));
        Assert.Equal(["Walkers: active, pending, -", "Idea: draft, owner, -"],
            await LinesAsync(bikash.Client, "community"));
        Assert.Equal(["Walkers: active, invited, -"], await LinesAsync(chandra.Client, "community"));

        await DoneAsync(CommunitiesApi.AnswerAsync(asha.Client, walkers, bikash.Id, "accept"));
        await DoneAsync(CommunitiesApi.RoleAsync(asha.Client, walkers, bikash.Id, "moderator"));
        Assert.Equal("Walkers: active, moderator, -", (await LinesAsync(bikash.Client, "community"))[0]);

        await DoneAsync(CommunitiesApi.ActAsync(asha.Client, walkers, "close"));
        Assert.Equal(["Walkers: closed, owner, -"], await LinesAsync(asha.Client, "community", Past));
        Assert.Equal(["Walkers: closed, moderator, -"], await LinesAsync(bikash.Client, "community", Past));
        Assert.Empty(await ItemsAsync(chandra.Client, "community"));
        Assert.Empty(await ItemsAsync(chandra.Client, "community", Past));
    }

    [Fact]
    public async Task CommunitiesHaveTheNumbersAndTheCoverOfTheirCardAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var walkers = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client, ("name", "Walkers"));
        await CommunitiesApi.JoinedAsync(bikash.Client, walkers);
        await ConnectAsync(asha, chandra);
        await DoneAsync(CommunitiesApi.InviteAsync(asha.Client, walkers, chandra.Id));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await CommunityPostsApi.SavedAsync(CommunityPostsApi.PostAsync(asha.Client, walkers));
        var last = await CommunityPostsApi.SavedAsync(CommunityPostsApi.PostAsync(asha.Client, walkers));
        await CoversApi.ApproveAsync(staff,
            await CoversApi.SentAsync(asha.Client, CoversApi.CommunityCover(walkers)));

        // The owner wrote both posts, the member saw none of them, and the invited person is no member yet.
        foreach (var (client, fresh) in new (HttpClient, int?)[]
                 {
                     (asha.Client, 0), (bikash.Client, 2), (chandra.Client, null)
                 })
        {
            var item = Assert.Single(await ItemsAsync(client, "community"))!;
            var card = (await CommunitiesApi.OpenedAsync(client, walkers))["card"]!;
            Assert.Equal((2, fresh), (item["members"]!.GetValue<int>(), item["newPosts"]?.GetValue<int>()));
            Assert.Equal(card["members"]!.GetValue<int>(), item["members"]!.GetValue<int>());
            Assert.Equal(card["newPosts"]?.GetValue<int>(), item["newPosts"]?.GetValue<int>());
            Assert.NotNull(item["cover"]!["small"]);
            Assert.Null(item["going"]);
        }

        await DoneAsync(CommunityPostsApi.MarkReadAsync(bikash.Client, walkers, last));
        await DoneAsync(CommunitiesApi.ActAsync(asha.Client, walkers, "close"));
        var past = Assert.Single(await ItemsAsync(bikash.Client, "community", Past))!;
        Assert.Equal((2, 0), (past["members"]!.GetValue<int>(), past["newPosts"]!.GetValue<int>()));
    }

    [Fact]
    public async Task ListingsShowWhoWaitsAndApplicationsTheirAnswerAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var book = await OpportunitiesApi.PublishedAsync(people, asha.Client, ("title", "Book"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await OpportunitiesApi.DraftedAsync(asha.Client, ("title", "Idea"));
        var application = await OpportunitiesApi.AppliedAsync(bikash.Client, book);
        Assert.Equal(["Idea: draft, publisher, 0", "Book: published, publisher, 1"],
            await LinesAsync(asha.Client, "opportunity"));
        Assert.Empty(await ItemsAsync(bikash.Client, "opportunity"));

        var waiting = Assert.Single(await ItemsAsync(bikash.Client, "application"))!;
        Assert.Equal(application, waiting["id"]!.GetValue<Guid>());
        Assert.Equal(book, waiting["opportunityId"]!.GetValue<Guid>());
        Assert.Equal("pending", waiting["status"]!.GetValue<string>());
        Assert.Equal("applicant", waiting["mine"]!.GetValue<string>());

        Assert.Equal(asha.Id, waiting["publisher"]!["userId"]!.GetValue<Guid>());
        Assert.NotNull(waiting["publisher"]!["photo"]!["small"]);
        Assert.Null(waiting["conversationId"]);
        Assert.All(await ItemsAsync(asha.Client, "opportunity"),
            item => Assert.Equal("Project collaboration", item!["category"]!["name"]!.GetValue<string>()));

        // The publisher can still answer after closing, and the applicant can no longer open the listing.
        await DoneAsync(OpportunitiesApi.ActAsync(asha.Client, book, "close"));
        Assert.Equal(["Book: closed, publisher, 1"], await LinesAsync(asha.Client, "opportunity", Past));
        Assert.Null(Assert.Single(await ItemsAsync(bikash.Client, "application"))!["opportunityId"]);
        var chat = await OpportunitiesApi.AcceptedAsync(asha.Client, book, application);
        Assert.Empty(await ItemsAsync(bikash.Client, "application"));
        Assert.Equal(["Book: accepted, applicant, -"], await LinesAsync(bikash.Client, "application", Past));
        var answered = Assert.Single(await ItemsAsync(bikash.Client, "application", Past))!;
        Assert.Equal(chat, answered["conversationId"]!.GetValue<Guid>());
        Assert.Equal(asha.Id, answered["publisher"]!["userId"]!.GetValue<Guid>());

        // A block closes the chat and takes the person away. What was applied for stays.
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        answered = Assert.Single(await ItemsAsync(bikash.Client, "application", Past))!;
        Assert.Equal("Book", answered["title"]!.GetValue<string>());
        Assert.Null(answered["publisher"]);
        Assert.Null(answered["conversationId"]);
    }

    [Fact]
    public async Task PlansNameTheirHostAndOrganizerAsTheCardsDoAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var tea = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Tea"));
        var talk = await EventsApi.PublishedAsync(people, asha.Client, ("title", "Talk"));
        await ActivitiesApi.JoinedAsync(bikash.Client, tea);
        await DoneAsync(EventsApi.RegisterAsync(bikash.Client, talk));

        // A cover is there for nobody until staff approved it, also not for the organizer.
        var cover = await CoversApi.SentAsync(asha.Client, CoversApi.EventCover(talk));
        Assert.Null((await OnlyAsync(asha.Client, "event"))["cover"]);
        Assert.Null((await OnlyAsync(bikash.Client, "event"))["cover"]);
        await CoversApi.ApproveAsync(staff, cover);
        await AssertLikeTheCardsAsync("");
        var organizer = (await OnlyAsync(bikash.Client, "event"))["organizer"]!;
        Assert.Equal(asha.Id, organizer["userId"]!.GetValue<Guid>());
        Assert.NotNull(organizer["username"]);
        Assert.NotNull(organizer["photo"]!["small"]);
        Assert.NotNull((await OnlyAsync(asha.Client, "event"))["cover"]!["expiresAt"]);

        // The next cover waits, and the approved one stays.
        await CoversApi.SentAsync(asha.Client, CoversApi.EventCover(talk));
        await AssertLikeTheCardsAsync("");

        // A block takes no seat away, but the username and the photo of the other person.
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        foreach (var (type, role) in new[] { ("activity", "host"), ("event", "organizer") })
        {
            var person = (await OnlyAsync(bikash.Client, type))[role]!;
            Assert.NotNull(person["displayName"]);
            Assert.Null(person["username"]);
            Assert.Null(person["photo"]);
        }

        await AssertLikeTheCardsAsync("");
        await DoneAsync(ActivitiesApi.ActAsync(asha.Client, tea, "cancel"));
        await DoneAsync(EventsApi.ActAsync(asha.Client, talk, "cancel"));
        await AssertLikeTheCardsAsync(Past);
        Assert.NotNull((await OnlyAsync(asha.Client, "event", Past))["cover"]);

        async Task AssertLikeTheCardsAsync(string when)
        {
            foreach (var client in new[] { asha.Client, bikash.Client })
            {
                var activity = await OnlyAsync(client, "activity", when);
                var activityCard = (await ActivitiesApi.OpenedAsync(client, tea))["card"]!;
                AssertSame(activityCard["host"], activity["host"]);
                Assert.Null(activity["organizer"]);
                Assert.Null(activity["cover"]);
                var held = await OnlyAsync(client, "event", when);
                var eventCard = (await EventsApi.OpenedAsync(client, talk))["card"]!;
                AssertSame(eventCard["organizer"], held["organizer"]);
                AssertSame(eventCard["cover"], held["cover"]);
                Assert.Null(held["host"]);
            }
        }
    }

    [Fact]
    public async Task OtherTypesNameNobodyAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var community = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CoversApi.ApproveAsync(staff,
            await CoversApi.SentAsync(asha.Client, CoversApi.CommunityCover(community)));
        await OpportunitiesApi.AppliedAsync(bikash.Client, await OpportunitiesApi.PublishedAsync(people, asha.Client));
        foreach (var (client, type) in new[]
                 {
                     (asha.Client, "community"), (asha.Client, "opportunity"), (bikash.Client, "application")
                 })
        {
            var item = await OnlyAsync(client, type);
            string[] others = type == "community" ? [] : ["cover", "members", "newPosts"];
            string[] only = type switch
            {
                "opportunity" => ["publisher"],
                "application" => ["category"],
                _ => ["publisher", "category"]
            };
            Assert.All(["host", "organizer", "going", "capacity", "conversationId", .. others, .. only], member =>
            {
                Assert.True(item.ContainsKey(member));
                Assert.Null(item[member]);
            });
        }
    }

    [Fact]
    public async Task OnlyWhatNeedsAnAnswerIsListedWhenAskedAsync()
    {
        const string Open = "&needsAnswer=true";
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        await ConnectAsync(asha, chandra);

        var quiet = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Quiet"));
        var walk = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Walk"), ("joining", "approval"));
        await EventsApi.PublishedAsync(people, asha.Client);
        var walkers = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client, ("name", "Walkers"),
            ("joining", "approval"));
        var book = await OpportunitiesApi.PublishedAsync(people, asha.Client, ("title", "Book"));
        foreach (var type in new[] { "activity", "event", "community", "opportunity", "application" })
        {
            Assert.Empty(await ItemsAsync(asha.Client, type, Open));
        }

        await ActivitiesApi.JoinedAsync(bikash.Client, quiet);
        await ActivitiesApi.JoinedAsync(bikash.Client, walk);
        await DoneAsync(ActivitiesApi.InviteAsync(asha.Client, walk, chandra.Id));
        await CommunitiesApi.JoinedAsync(bikash.Client, walkers);
        await DoneAsync(CommunitiesApi.InviteAsync(asha.Client, walkers, chandra.Id));
        await OpportunitiesApi.AppliedAsync(bikash.Client, book);
        Assert.Equal(["Walk: published, host, 1"], await LinesAsync(asha.Client, "activity", Open));
        Assert.Equal(["Walkers: active, owner, 1"], await LinesAsync(asha.Client, "community", Open));
        Assert.Equal(["Book: published, publisher, 1"], await LinesAsync(asha.Client, "opportunity", Open));
        Assert.Equal(["Walk: published, invited, -"], await LinesAsync(chandra.Client, "activity", Open));
        Assert.Equal(["Walkers: active, invited, -"], await LinesAsync(chandra.Client, "community", Open));
        foreach (var type in new[] { "activity", "event", "community", "application" })
        {
            Assert.Empty(await ItemsAsync(bikash.Client, type, Open));
        }

        // Once it is answered, it is gone from here and stays in the whole list.
        await DoneAsync(ActivitiesApi.DecideAsync(asha.Client, walk, bikash.Id, "accept"));
        await ActivitiesApi.JoinedAsync(chandra.Client, walk);
        Assert.Empty(await ItemsAsync(asha.Client, "activity", Open));
        Assert.Empty(await ItemsAsync(chandra.Client, "activity", Open));
        Assert.Equal(2, (await ItemsAsync(asha.Client, "activity")).Count);
    }

    [Fact]
    public async Task PlansCountTheirSeatsAndOpenTheirChatAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        await ConnectAsync(asha, chandra);

        var draft = await ActivitiesApi.DraftedAsync(people, asha.Client, ("capacity", 6));
        var item = await OnlyAsync(asha.Client, "activity");
        Assert.Equal((1, 6), Seats(item));
        Assert.Null(item["conversationId"]);
        await DoneAsync(ActivitiesApi.ActAsync(asha.Client, draft, "publish"));
        await ActivitiesApi.JoinedAsync(bikash.Client, draft);
        await DoneAsync(ActivitiesApi.InviteAsync(asha.Client, draft, chandra.Id));
        var chat = await ActivitiesApi.ChatOfAsync(asha.Client, draft);
        foreach (var client in new[] { asha.Client, bikash.Client })
        {
            item = await OnlyAsync(client, "activity");
            Assert.Equal((2, 6), Seats(item));
            Assert.Equal(chat, item["conversationId"]!.GetValue<Guid>());
        }

        // An invited person knows how many go, and is in no chat yet.
        item = await OnlyAsync(chandra.Client, "activity");
        Assert.Equal((2, 6), Seats(item));
        Assert.Null(item["conversationId"]);

        var talk = await EventsApi.PublishedAsync(people, asha.Client, ("capacity", 40));
        await DoneAsync(EventsApi.RegisterAsync(bikash.Client, talk));
        foreach (var client in new[] { asha.Client, bikash.Client })
        {
            item = await OnlyAsync(client, "event");
            Assert.Equal((1, 40), Seats(item));
            Assert.Null(item["conversationId"]);
        }

        static (int, int) Seats(JsonObject item) =>
            (item["going"]!.GetValue<int>(), item["capacity"]!.GetValue<int>());
    }

    [Fact]
    public async Task ABlockTakesARequestAwayButNotASeatAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var walk = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Walk"), ("joining", "approval"));
        var tea = await ActivitiesApi.PublishedAsync(people, asha.Client, ("title", "Tea"));
        await ActivitiesApi.JoinedAsync(bikash.Client, walk);
        await ActivitiesApi.JoinedAsync(bikash.Client, tea);
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        Assert.Equal(["Tea: published, accepted, -"], await LinesAsync(bikash.Client, "activity"));
        Assert.Equal(["Tea: published, host, 0", "Walk: published, host, 0"],
            (await LinesAsync(asha.Client, "activity")).Order());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = DiscoveryApi.People();
        await ActivitiesApi.AssertGuardedAsync(people, client => MineAsync(client, "?type=activity"));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.HiddenAsync();
        await ActivitiesApi.PublishedAsync(people, asha.Client);
        await EventsApi.PublishedAsync(people, asha.Client);
        await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        var listing = await OpportunitiesApi.PublishedAsync(people, asha.Client);
        using (var chandra = await people.VisibleAsync())
        {
            await OpportunitiesApi.AppliedAsync(chandra.Client, listing);
        }

        foreach (var type in new[] { "activity", "event", "community", "opportunity", "application" })
        {
            Assert.Empty(await ItemsAsync(bikash.Client, type));
            Assert.Empty(await ItemsAsync(bikash.Client, type, Past));
        }

        foreach (var query in new[]
                 {
                     "", "?type=place", "?type=Activity", "?type=activity&when=soon", "?type=activity&limit=0",
                     "?type=activity&limit=51", "?type=activity&cursor=made-up"
                 })
        {
            await RefusedAsync(MineAsync(asha.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }

    private static async Task<JsonObject> OnlyAsync(HttpClient client, string type, string more = "") =>
        Assert.Single(await ItemsAsync(client, type, more))!.AsObject();

    private static void AssertSame(JsonNode? expected, JsonNode? actual) =>
        Assert.True(JsonNode.DeepEquals(expected, actual), $"Expected {expected} instead of {actual}.");
}
