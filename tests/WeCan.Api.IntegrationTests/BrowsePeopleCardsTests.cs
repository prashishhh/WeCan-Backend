using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PeopleApi;
using static WeCan.Api.IntegrationTests.SwipingApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// BrowsePeopleCards: whose card comes, and when it comes back. Every test looks for a language of its own, because the
/// tests share their people.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowsePeopleCardsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var near = await PersonAsync(people, ("languages", new JsonArray("bajjika")));
        using var far = await PersonAsync(people, ("languages", new JsonArray("bajjika")),
            ("areaCode", "np-kathmandu-kathmandu"));

        // The cards are those of the list, in its order, and there is no cursor to keep.
        using var response = await CardsAsync(asha.Client, "?language=bajjika");
        var page = await AccountNamesApi.OkAsync(response);
        Assert.Equal(["items"], page.Select(member => member.Key));
        using var list = await BrowseAsync(asha.Client, "?language=bajjika");
        Assert.True(JsonNode.DeepEquals(
            new JsonArray([.. (await AccountNamesApi.OkAsync(list))["items"]!.AsArray().Select(WithoutPhoto)]),
            new JsonArray([.. page["items"]!.AsArray().Select(WithoutPhoto)])));
        Assert.Equal([near.Id], await ShownAsync(asha.Client, "?language=bajjika&limit=1"));

        // Both kinds of choice take the card away, and the next one moves up. The list itself stays complete.
        await SavedAsync(asha.Client, near.Id, "not_now");
        Assert.Equal([far.Id], await ShownAsync(asha.Client, "?language=bajjika&limit=1"));
        await SavedAsync(asha.Client, far.Id);
        Assert.Empty(await ShownAsync(asha.Client, "?language=bajjika"));
        Assert.Equal([near.Id, far.Id], await FoundAsync(asha.Client, "?language=bajjika"));
    }

    // The links to a photo are signed anew each time.
    private static JsonNode? WithoutPhoto(JsonNode? item)
    {
        var copy = item!.DeepClone().AsObject();
        copy.Remove("photo");
        return copy;
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = SwipingApi.People();
        await AssertClosedAsync(people.Api, client => CardsAsync(client));
        using var asha = await people.VisibleAsync();
        foreach (var query in new[] { "?intent=dating", "?minAge=17", "?limit=0", "?limit=51" })
        {
            await RefusedAsync(CardsAsync(asha.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }

        using var newcomer = await people.HiddenAsync();
        await RefusedAsync(CardsAsync(newcomer.Client), HttpStatusCode.Conflict, "profile_incomplete");
        foreach (var feature in new[] { DiscoveryFeature.Swiping, DiscoveryFeature.People })
        {
            people.Switches.On.Remove(feature);
            await RefusedAsync(CardsAsync(asha.Client), HttpStatusCode.NotFound, "not_found");
            people.Switches.On.Add(feature);
        }
    }

    [Fact]
    public async Task ACardComesBackAfterItsTimeAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await PersonAsync(people, ("languages", new JsonArray("awadhi")));
        using var chandra = await PersonAsync(people, ("languages", new JsonArray("awadhi")));
        await SavedAsync(asha.Client, bikash.Id, "not_now");
        await SavedAsync(asha.Client, chandra.Id);
        var clock = people.Api.Registration.Clock;

        clock.Advance(PersonChoiceRules.NotNowFor - TimeSpan.FromMinutes(1));
        using (var early = await people.AgainAsync(asha))
        {
            Assert.Empty(await ShownAsync(early.Client, "?language=awadhi"));
        }

        // The time itself decides, also while the cleanup is late.
        clock.Advance(TimeSpan.FromMinutes(1));
        using (var later = await people.AgainAsync(asha))
        {
            Assert.Equal([bikash.Id], await ShownAsync(later.Client, "?language=awadhi"));
        }

        await CleanUpChoicesAsync(people);
        Assert.Equal(0, await KeptAsync(people, asha, bikash));
        Assert.Equal(1, await KeptAsync(people, asha, chandra));
    }

    [Fact]
    public async Task ContactKeepsACardAwayAndADeclineIsNotToldAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await PersonAsync(people, ("languages", new JsonArray("bhojpuri")));
        using var bikash = await PersonAsync(people, ("languages", new JsonArray("bhojpuri")));
        const string Query = "?language=bhojpuri";
        async Task AssertShownAsync(bool toAsha, bool toBikash)
        {
            Assert.Equal(toAsha, (await ShownAsync(asha.Client, Query)).Contains(bikash.Id));
            Assert.Equal(toBikash, (await ShownAsync(bikash.Client, Query)).Contains(asha.Id));
        }

        await AssertShownAsync(true, true);
        var request = await SentAsync(asha.Client, bikash.Id);
        await AssertShownAsync(false, false);

        // Bikash does not meet the person again whom they just declined. For Asha it looks like a request that ran out.
        await ClosedAsync(bikash.Client, request, "decline");
        await AssertShownAsync(true, false);

        // Bikash can still start over. A connection that ended keeps both cards away for a while.
        var second = await SentAsync(bikash.Client, asha.Id);
        await ClosedAsync(asha.Client, second, "accept");
        await AssertShownAsync(false, false);
        using var removed = await RemoveAsync(asha.Client, second);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await AssertShownAsync(false, false);
    }

    [Fact]
    public async Task WhoeverCannotBeSeenHasNoCardAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var blocked = await PersonAsync(people, ("languages", new JsonArray("rajbanshi")));
        using var blocker = await PersonAsync(people, ("languages", new JsonArray("rajbanshi")));
        using var suspended = await PersonAsync(people, ("languages", new JsonArray("rajbanshi")));
        using var hidden = await PersonAsync(people, ("languages", new JsonArray("rajbanshi")));
        Assert.Equal(4, (await ShownAsync(asha.Client, "?language=rajbanshi")).Length);

        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, blocked.Id));
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(blocker.Client, asha.Id));
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", suspended.Id);
        using var gone = await VisibilityAsync(hidden.Client, visible: false);
        await AccountNamesApi.OkAsync(gone);
        Assert.Empty(await ShownAsync(asha.Client, "?language=rajbanshi"));
    }
}
