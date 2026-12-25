using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BrowseNowSessions: people nearby with a shared intent, or connections, and only while it runs.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowseNowSessionsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-humla-chankheli");
        using var bikash = await NowApi.PersonAsync(people, "np-humla-chankheli");
        using var away = await NowApi.PersonAsync(people, "np-humla-tajakot");
        using var connected = await NowApi.PersonAsync(people, "np-humla-tajakot");
        await ConnectAsync(asha, connected);
        var nearby = await StartedAsync(asha.Client);
        Assert.Equal([nearby], await SeenAsync(bikash.Client));
        Assert.Empty(await SeenAsync(away.Client));
        Assert.Empty(await SeenAsync(connected.Client));
        Assert.Empty(await SeenAsync(asha.Client));

        // Without a shared intent it is not for this person (C14).
        await PeopleApi.ChangeAsync(bikash, ("intents", new JsonArray("fitness")));
        Assert.Empty(await SeenAsync(bikash.Client));
        await PeopleApi.ChangeAsync(bikash, ("areaCode", "np-humla-chankheli"));
        Assert.Equal([nearby], await SeenAsync(bikash.Client));

        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, nearby, "end"));
        var closed = await StartedAsync(asha.Client, ("audience", "connections"));
        Assert.Equal([closed], await SeenAsync(connected.Client));
        Assert.Empty(await SeenAsync(bikash.Client));

        // A hidden person may look around (C13), and a photo that waits is no obstacle.
        using var hidden = await people.HiddenAsync();
        await RefusedAsync(NowApi.BrowseAsync(hidden.Client), HttpStatusCode.Conflict, "profile_incomplete");
        await PeopleApi.ChangeAsync(hidden, ("areaCode", "np-humla-chankheli"));
        var other = await StartedAsync(bikash.Client);
        Assert.Equal([other], await SeenAsync(hidden.Client));
    }

    [Fact]
    public async Task PagesFollowTheNewestFirstAsync()
    {
        await using var people = NowApi.People();
        using var viewer = await NowApi.PersonAsync(people, "np-humla-sarkegad");
        var started = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            using var person = await NowApi.PersonAsync(people, "np-humla-sarkegad");
            started.Insert(0, await StartedAsync(person.Client));
            people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        using var response = await NowApi.BrowseAsync(viewer.Client, "?limit=2");
        var page = await AccountNamesApi.OkAsync(response);
        Assert.Equal(2, page["items"]!.AsArray().Count);
        Assert.Equal(started, await SeenAsync(viewer.Client));
        Assert.Equal([started[2]], await SeenAsync(viewer.Client, "?limit=2&cursor=" + page["nextCursor"]));
    }

    [Fact]
    public async Task ASessionLeavesTheListAtOnceAsync()
    {
        await using var people = NowApi.People();
        using var viewer = await NowApi.PersonAsync(people, "np-dolpa-kaike");
        using var blocked = await NowApi.PersonAsync(people, "np-dolpa-kaike");
        using var hidden = await NowApi.PersonAsync(people, "np-dolpa-kaike");
        using var suspended = await NowApi.PersonAsync(people, "np-dolpa-kaike");
        using var timed = await NowApi.PersonAsync(people, "np-dolpa-kaike");
        await StartedAsync(blocked.Client);
        var hiding = await StartedAsync(hidden.Client);
        var leaving = await StartedAsync(suspended.Client);
        var last = await StartedAsync(timed.Client, ("minutes", 30));
        Assert.Equal(4, (await SeenAsync(viewer.Client)).Length);

        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(blocked.Client, viewer.Id));
        using var gone = await VisibilityAsync(hidden.Client, visible: false);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", suspended.Id);
        Assert.Equal([last], await SeenAsync(viewer.Client));

        // Hiding and leaving end a session for good, so it does not come back with the person.
        Assert.Equal((short)NowStatus.Ended, await SessionStatusAsync(people, hiding));
        Assert.Equal((short)NowStatus.Ended, await SessionStatusAsync(people, leaving));

        // The job that closes it has not run yet.
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(30));
        using var later = await people.AgainAsync(viewer);
        Assert.Empty(await SeenAsync(later.Client));
        Assert.Equal((short)NowStatus.Active, await SessionStatusAsync(people, last));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => NowApi.BrowseAsync(client), ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=made-up" })
        {
            await RefusedAsync(NowApi.BrowseAsync(asha.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(NowApi.BrowseAsync(asha.Client), HttpStatusCode.NotFound, "not_found");
    }
}
