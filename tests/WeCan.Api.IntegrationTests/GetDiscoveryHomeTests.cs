using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetDiscoveryHome: the start of every list, as that list itself shows it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetDiscoveryHomeTests
{
    private const string Area = "np-kathmandu-kathmandu";

    private static readonly string[] Lists =
        ["people", "activities", "events", "communities", "places", "opportunities"];

    private static Guid[] Ids(JsonObject home, string list, string id) =>
        [.. home[list]!.AsArray().Select(card => card![id]!.GetValue<Guid>())];

    [Fact]
    public async Task SuccessAsync()
    {
        await using var places = await PlacesApi.StartAsync();
        var people = places.People;
        people.Switches.On.UnionWith(Enum.GetValues<DiscoveryFeature>());
        await places.RefreshAsync(PlacesApi.Cafe(1));
        using var asha = await PeopleApi.PersonAsync(people, ("areaCode", Area));
        using var bikash = await PeopleApi.PersonAsync(people, ("areaCode", "np-kaski-pokhara"));

        var walk = await ActivitiesApi.PublishedAsync(people, bikash.Client, ("areaCode", Area));
        var elsewhere = await ActivitiesApi.PublishedAsync(people, bikash.Client);
        var cleanUp = await EventsApi.PublishedAsync(people, bikash.Client, ("areaCode", Area));
        var local = await CommunitiesApi.OpenedByStaffAsync(people, bikash.Client, ("areaCode", Area));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        var global = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client, ("scope", "global"),
            ("areaCode", null));
        var onSite = await OpportunitiesApi.PublishedAsync(people, bikash.Client, ("areaCode", Area));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        var remote = await OpportunitiesApi.PublishedAsync(people, bikash.Client, ("areaCode", null),
            ("workArrangement", "remote"));
        var session = await NowApi.StartedAsync(asha.Client);
        await SentAsync(bikash.Client, asha.Id);
        await people.DispatchAsync();

        var home = await OpenedHomeAsync(asha.Client);
        Assert.Equal(["area", "missing", "unread", "nowSession", .. Lists], home.Select(member => member.Key));
        Assert.Equal(Area, home["area"]!["code"]!.GetValue<string>());
        Assert.Empty(home["missing"]!.AsArray());
        Assert.Equal((await ItemsAsync(NotificationsAsync(asha.Client))).Count, home["unread"]!.GetValue<int>());
        Assert.Equal(session, home["nowSession"]!["sessionId"]!.GetValue<Guid>());
        Assert.NotEmpty(home["people"]!.AsArray());
        Assert.DoesNotContain(asha.Id, Ids(home, "people", "userId"));
        Assert.Equal([walk], Ids(home, "activities", "activityId"));
        Assert.Equal([cleanUp], Ids(home, "events", "eventId"));
        Assert.Equal([global, local], Ids(home, "communities", "communityId").Intersect([global, local]));
        Assert.Equal("Himalayan Java", Assert.Single(home["places"]!.AsArray())!["name"]!.GetValue<string>());
        Assert.Equal([remote, onSite], Ids(home, "opportunities", "opportunityId").Intersect([remote, onSite]));

        // Looking at another area changes the lists and not the saved area.
        var other = await OpenedHomeAsync(asha.Client, "?area=np-kaski-pokhara");
        Assert.Equal(Area, other["area"]!["code"]!.GetValue<string>());
        Assert.Contains(elsewhere, Ids(other, "activities", "activityId"));
        Assert.DoesNotContain(walk, Ids(other, "activities", "activityId"));
        Assert.DoesNotContain(local, Ids(other, "communities", "communityId"));
        Assert.Contains(global, Ids(other, "communities", "communityId"));
        Assert.Empty(other["places"]!.AsArray());
    }

    [Fact]
    public async Task SomebodyNewSeesWhatIsPublicAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var newcomer = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        Member[] publishers = [asha, bikash, chandra];
        for (var i = 0; i < 7; i++)
        {
            await OpportunitiesApi.PublishedAsync(people, publishers[i % 3].Client, ("title", $"Listing {i}"));
            people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var home = await OpenedHomeAsync(newcomer.Client);
        Assert.Null(home["area"]);
        Assert.Equal(["intents", "interests", "area", "bio", "photo"],
            DiscoveryProfileApi.Strings(home["missing"]));
        Assert.Null(home["people"]);
        Assert.Null(home["nowSession"]);
        Assert.Equal(6, home["opportunities"]!.AsArray().Count);
        Assert.Equal("Listing 6", home["opportunities"]![0]!["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task NothingShowsThatItsOwnListHidesAsync()
    {
        await using var people = DiscoveryApi.People();
        const string Quiet = "np-humla-simkot";
        using var asha = await PeopleApi.PersonAsync(people, ("areaCode", Quiet));
        using var bikash = await PeopleApi.PersonAsync(people, ("areaCode", Quiet));

        await ActivitiesApi.PublishedAsync(people, bikash.Client, ("areaCode", Quiet), ("visibility", "invite_only"));
        await ActivitiesApi.DraftedAsync(people, bikash.Client, ("areaCode", Quiet));
        await CommunitiesApi.OpenedByStaffAsync(people, bikash.Client, ("areaCode", Quiet),
            ("visibility", "invite_only"));
        var blocked = await OpportunitiesApi.PublishedAsync(people, bikash.Client, ("areaCode", Quiet));
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));

        var home = await OpenedHomeAsync(asha.Client);
        Assert.Empty(home["activities"]!.AsArray());
        Assert.DoesNotContain(Quiet, home["communities"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain(blocked, Ids(home, "opportunities", "opportunityId"));
        Assert.DoesNotContain(bikash.Id, Ids(home, "people", "userId"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = DiscoveryApi.People();
        await DiscoveryProfileApi.AssertClosedAsync(people.Api, client => HomeAsync(client), ChatApi.ChatScope);

        using var asha = await people.VisibleAsync();
        await RefusedAsync(HomeAsync(asha.Client, "?area=Kathmandu!"), HttpStatusCode.BadRequest, "invalid_input");

        // A feature that is switched off says nothing about itself.
        await NowApi.StartedAsync(asha.Client);
        people.Switches.On.Clear();
        var closed = await OpenedHomeAsync(asha.Client);
        Assert.All(Lists, list => Assert.Null(closed[list]));
        Assert.Null(closed["nowSession"]);
    }
}
