using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PeopleApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// BrowsePeople: who is listed, in which order, and what a card says. Every test looks for a language of its own,
/// because the tests share their people.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowsePeopleTests
{
    private const string Kathmandu = "np-kathmandu-kathmandu";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var near = await PersonAsync(people, ("languages", new JsonArray("limbu")));
        using var little = await PersonAsync(people, ("languages", new JsonArray("limbu")),
            ("intents", new JsonArray("study")), ("interests", new JsonArray("trekking")));
        using var far = await PersonAsync(people, ("languages", new JsonArray("limbu")), ("areaCode", Kathmandu),
            ("showAge", false));
        using var other = await PersonAsync(people, ("languages", new JsonArray("limbu")),
            ("intents", new JsonArray("fitness")));

        // The nearer of two equal ones is first, and sharing more counts for more than being near. A person who looks
        // for something else is not listed.
        using var first = await BrowseAsync(asha.Client, "?language=limbu&limit=2");
        var page = await AccountNamesApi.OkAsync(first);
        var items = page["items"]!.AsArray();
        Assert.Equal([near.Id, far.Id], items.Select(item => item!["userId"]!.GetValue<Guid>()));
        Assert.Equal([little.Id],
            await FoundAsync(asha.Client, "?language=limbu&limit=2&cursor=" + page["nextCursor"]));

        var card = items[0]!.AsObject();
        Assert.Equal(["userId", "displayName", "username", "age", "area", "sameArea", "distanceKm", "intents",
            "sharedInterests", "photo", "contact"], card.Select(member => member.Key));
        Assert.InRange(card["age"]!.GetValue<int>(), 18, 120);
        Assert.Equal("np-kaski-pokhara", card["area"]!["code"]!.GetValue<string>());
        Assert.True(card["sameArea"]!.GetValue<bool>());
        Assert.Null(card["distanceKm"]);
        Assert.Equal(["friendship", "study"], Strings(card["intents"]));
        Assert.Equal(["coffee-and-tea", "trekking"], Strings(card["sharedInterests"]));
        Assert.StartsWith("https://photos.wecan.test/", card["photo"]!["small"]!.GetValue<string>(),
            StringComparison.Ordinal);
        Assert.Equal("none", card["contact"]!["state"]!.GetValue<string>());
        Assert.Null(card["contact"]!["id"]);

        // A rounded distance between the two cities, and no age that its person does not show.
        Assert.False(items[1]!["sameArea"]!.GetValue<bool>());
        Assert.Equal(140, items[1]!["distanceKm"]!.GetValue<int>());
        Assert.Null(items[1]!["age"]);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => BrowseAsync(client));

        using var asha = await people.VisibleAsync();
        foreach (var query in new[]
                 {
                     "?intent=dating", "?interest=A", "?area=Pokhara", "?language=a--b", "?minAge=17", "?maxAge=121",
                     "?minAge=40&maxAge=30", "?minAge=old", "?limit=0", "?limit=51", "?cursor=AAAAAA"
                 })
        {
            using var refused = await BrowseAsync(asha.Client, query);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
        }

        // People needs the setup (C5). An approved photo is not needed to look around, because it may wait for staff.
        using var newcomer = await people.HiddenAsync();
        using var unfinished = await BrowseAsync(newcomer.Client);
        Assert.Equal(["intents", "interests", "area", "bio"],
            Strings((await AssertProblemAsync(unfinished, HttpStatusCode.Conflict, "profile_incomplete"))["missing"]));
        await ChangeAsync(newcomer);
        using var finished = await BrowseAsync(newcomer.Client);
        Assert.Equal(HttpStatusCode.OK, finished.StatusCode);

        people.Switches.On.Remove(DiscoveryFeature.People);
        using var closed = await BrowseAsync(asha.Client);
        await AssertProblemAsync(closed, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task FiltersNarrowTheListAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var shown = await PersonAsync(people, ("languages", new JsonArray("magar")));
        using var secret = await PersonAsync(people, ("languages", new JsonArray("magar")), ("showAge", false),
            ("areaCode", Kathmandu), ("interests", new JsonArray("music")), ("intents", new JsonArray("fitness")));
        var api = people.Api.Registration;
        await api.ExecuteAsync(
            "UPDATE wecan.user_profiles SET date_of_birth = current_date - interval '40 years' WHERE user_id = ANY($1)",
            new[] { shown.Id, secret.Id });

        Assert.Equal([shown.Id], await FoundAsync(asha.Client, "?language=magar"));
        Assert.Equal([secret.Id], await FoundAsync(asha.Client, "?language=magar&intent=fitness"));
        const string Both = "?language=magar&intent=study&intent=fitness";
        Assert.Equal(2, (await FoundAsync(asha.Client, Both)).Length);
        Assert.Equal([secret.Id], await FoundAsync(asha.Client, Both + "&interest=music"));
        Assert.Equal(2, (await FoundAsync(asha.Client, Both + "&interest=music&interest=trekking")).Length);
        Assert.Equal([secret.Id], await FoundAsync(asha.Client, Both + "&area=" + Kathmandu));
        Assert.Empty(await FoundAsync(asha.Client, Both + "&area=np-nowhere"));

        // Whoever hides their age is found by no filter of ages, so the filter never tells it.
        Assert.Equal([shown.Id], await FoundAsync(asha.Client, Both + "&minAge=40&maxAge=40"));
        Assert.Equal([shown.Id], await FoundAsync(asha.Client, Both + "&minAge=18"));
        Assert.Equal([shown.Id], await FoundAsync(asha.Client, Both + "&maxAge=120"));
        Assert.Empty(await FoundAsync(asha.Client, Both + "&minAge=41"));
        Assert.Empty(await FoundAsync(asha.Client, Both + "&maxAge=39"));
    }

    [Fact]
    public async Task AHiddenPersonCanLookAroundAndIsNotListedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        await ChangeAsync(asha);
        using var bikash = await PersonAsync(people, ("languages", new JsonArray("rai")));
        using var chandra = await PersonAsync(people, ("languages", new JsonArray("rai")),
            ("intents", new JsonArray("fitness")));

        Assert.Equal([bikash.Id], await FoundAsync(asha.Client, "?language=rai"));
        Assert.Equal(2, (await FoundAsync(asha.Client, "?language=rai&intent=study&intent=fitness")).Length);

        using var hidden = await VisibilityAsync(bikash.Client, visible: false);
        await AccountNamesApi.OkAsync(hidden);
        Assert.Equal([chandra.Id], await FoundAsync(asha.Client, "?language=rai&intent=study&intent=fitness"));
        Assert.Equal([chandra.Id], await FoundAsync(bikash.Client, "?language=rai&intent=fitness"));
    }

    [Fact]
    public async Task WhoeverCannotBeSeenLeavesNoGapInAPageAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        var others = new List<Member>();
        for (var i = 0; i < 5; i++)
        {
            others.Add(await PersonAsync(people, ("languages", new JsonArray("sherpa"))));
        }

        try
        {
            var order = await FoundAsync(asha.Client, "?language=sherpa");
            Assert.Equal(5, order.Length);
            var blocker = others.Single(person => person.Id == order[0]);
            await SafetyApi.DoneAsync(SafetyApi.BlockAsync(blocker.Client, asha.Id));
            await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, order[1]));
            await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", order[2]);

            using var first = await BrowseAsync(asha.Client, "?language=sherpa&limit=2");
            var page = await AccountNamesApi.OkAsync(first);
            Assert.Equal(order[3..], page["items"]!.AsArray().Select(item => item!["userId"]!.GetValue<Guid>()));
            Assert.Null(page["nextCursor"]);
            Assert.DoesNotContain(asha.Id, await FoundAsync(blocker.Client, "?area=np-kaski-pokhara&limit=50"));
        }
        finally
        {
            others.ForEach(person => person.Dispose());
        }
    }

    [Fact]
    public async Task AProfileThatChangedLatelyComesFirstAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var one = await PersonAsync(people, ("languages", new JsonArray("tharu")));
        using var two = await PersonAsync(people, ("languages", new JsonArray("tharu")));
        foreach (var (old, fresh) in new[] { (one, two), (two, one) })
        {
            await StaffApi.OwnerAsync("""
                UPDATE wecan.discovery_profiles
                SET created_at = '2026-01-01Z',
                    updated_at = CASE WHEN user_id = $1 THEN timestamptz '2026-02-01Z' ELSE '2027-01-01Z' END
                WHERE user_id IN ($1, $2)
                """, old.Id, fresh.Id);
            Assert.Equal([fresh.Id, old.Id], await FoundAsync(asha.Client, "?language=tharu"));
        }
    }

    [Fact]
    public async Task ACardSaysWhatIsBetweenTheTwoAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await PersonAsync(people, ("languages", new JsonArray("doteli")));
        await ChangeAsync(asha, ("languages", new JsonArray("doteli")));
        async Task AssertContactAsync(string mine, string theirs, Guid? id)
        {
            foreach (var (person, state) in new[] { (asha, mine), (bikash, theirs) })
            {
                var card = Assert.Single(await ItemsAsync(BrowseAsync(person.Client, "?language=doteli")));
                Assert.Equal(state, card!["contact"]!["state"]!.GetValue<string>());
                Assert.Equal(id, card["contact"]!["id"]?.GetValue<Guid>());
            }
        }

        var request = await SentAsync(asha.Client, bikash.Id);
        await AssertContactAsync("request_sent", "request_received", request);
        await ClosedAsync(bikash.Client, request, "accept");
        await AssertContactAsync("connected", "connected", request);
        using var removed = await RemoveAsync(asha.Client, request);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await AssertContactAsync("none", "none", null);

        // A request that ran out does not wait any more, although no cleanup ran.
        var second = await SentAsync(bikash.Client, asha.Id);
        await AssertContactAsync("request_received", "request_sent", second);
        await StaffApi.OwnerAsync("""
            UPDATE wecan.connections SET created_at = '2026-01-01Z', expires_at = '2027-01-01 10:00Z' WHERE id = $1
            """, second);
        await AssertContactAsync("none", "none", null);
    }
}
