using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SearchDiscovery: one search through every list, in English and Nepali.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SearchDiscoveryTests
{
    private static readonly string[] Lists = ["activities", "events", "communities", "places", "opportunities"];

    [Fact]
    public async Task SuccessAsync()
    {
        await using var places = await PlacesApi.StartAsync();
        var people = places.People;
        people.Switches.On.UnionWith(Enum.GetValues<DiscoveryFeature>());
        await places.RefreshAsync(PlacesApi.Cafe(1, "Rhodolake Café"), PlacesApi.Cafe(2));
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();

        var walk = await ActivitiesApi.PublishedAsync(people, bikash.Client, ("title", "Rhodolake walk"));
        await ActivitiesApi.PublishedAsync(people, bikash.Client);
        var cleanUp = await EventsApi.PublishedAsync(people, bikash.Client, ("venue", "Hall (rhodolake), 2nd floor"));
        var walkers = await CommunitiesApi.OpenedByStaffAsync(people, bikash.Client, ("name", "Walkers of Rhodolake"));
        var book = await OpportunitiesApi.PublishedAsync(people, bikash.Client,
            ("description", "A book about RHODOLAKE and its boats."));

        // The start of a word is enough, in any case and without its accents.
        foreach (var text in new[] { "rhodolake", "RHODO", "  Rhódolak! " })
        {
            var found = await FoundAsync(asha.Client, text);
            Assert.Equal(Lists, found.Select(member => member.Key));
            Assert.Equal([walk], Ids(found, "activities", "activityId"));
            Assert.Equal([cleanUp], Ids(found, "events", "eventId"));
            Assert.Equal([walkers], Ids(found, "communities", "communityId"));
            Assert.Equal("Rhodolake Café", Assert.Single(found["places"]!.AsArray())!["name"]!.GetValue<string>());
            Assert.Equal([book], Ids(found, "opportunities", "opportunityId"));
        }

        // Every word counts, and the list gives the same answer.
        Assert.Equal([walk], Ids(await FoundAsync(asha.Client, "walk rhodo"), "activities", "activityId"));
        Assert.Empty(Ids(await FoundAsync(asha.Client, "rhodolake cycling"), "activities", "activityId"));
        Assert.Empty(Ids(await FoundAsync(asha.Client, "hodolake"), "activities", "activityId"));
        Assert.Equal([walk], await ActivitiesApi.SeenAsync(asha.Client, "?q=rhodolake"));
        Assert.Equal([cleanUp], await EventsApi.SeenAsync(asha.Client, "?q=rhodolake"));
        Assert.Equal([walkers], await CommunitiesApi.SeenAsync(asha.Client, "?q=rhodolake"));
        Assert.Equal([book], await OpportunitiesApi.SeenAsync(asha.Client, "?q=rhodolake"));
        Assert.Equal(["Rhodolake Café"], await PlacesApi.NamesAsync(asha.Client, "?q=cafe%20rhodolake"));

        // An area narrows it, and a changed title is found by its new words only.
        Assert.Empty(Ids(await FoundAsync(asha.Client, "rhodolake", "&area=np-kathmandu-kathmandu"), "activities",
            "activityId"));
        await DoneAsync(ActivitiesApi.UpdateAsync(bikash.Client, walk,
            ActivitiesApi.Plan(people, ("title", "Magnoriver walk"))));
        Assert.Empty(Ids(await FoundAsync(asha.Client, "rhodolake"), "activities", "activityId"));
        Assert.Equal([walk], Ids(await FoundAsync(asha.Client, "magnoriver"), "activities", "activityId"));
    }

    [Fact]
    public async Task NepaliIsFoundInEverySpellingAsync()
    {
        await using var people = DiscoveryApi.People();
        const string Area = "np-kaski-pokhara";
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        var concert = await ActivitiesApi.PublishedAsync(people, bikash.Client,
            ("title", "फूलबारीमा साँझको सङ्गीत"), ("category", "sports"), ("areaCode", Area));

        // Long and short vowels, both nasal dots, the nasal letter, and signs around a word.
        foreach (var text in new[] { "फूलबारीमा", "फुलबारि", "साँझको", "सांझको", "सङ्गीत", "संगीत", "«सङ्गित»।" })
        {
            Assert.Contains(concert, await ActivitiesApi.SeenAsync(asha.Client,
                $"?q={Uri.EscapeDataString("फूलबारी " + text)}"));
        }

        // The names of the category and the area are found in both languages, whatever the title is written in.
        foreach (var text in new[] { "sports", "खेलकुद", "pokhara", "पोखरा", "kaski", "sports in", "कास्की" })
        {
            var found = await ActivitiesApi.SeenAsync(asha.Client, $"?q={Uri.EscapeDataString("फूलबारी " + text)}");
            Assert.Equal(text != "sports in", found.Contains(concert));
        }
    }

    [Fact]
    public async Task NothingIsFoundThatIsNotForEverybodyAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await ActivitiesApi.PublishedAsync(people, bikash.Client, ("title", "Junipath"), ("visibility", "invite_only"));
        await ActivitiesApi.DraftedAsync(people, bikash.Client, ("title", "Junipath"));
        await ActivitiesApi.PublishedAsync(people, bikash.Client, ("meetingPlace", "Junipath gate"));
        await EventsApi.DraftedAsync(people, bikash.Client, ("title", "Junipath"));
        await CommunitiesApi.OpenedByStaffAsync(people, bikash.Client, ("name", "Junipath"),
            ("visibility", "invite_only"));
        await CommunitiesApi.OpenedByStaffAsync(people, chandra.Client, ("rules", "Meet at Junipath."));
        await OpportunitiesApi.DraftedAsync(bikash.Client, ("title", "Junipath"));
        await AssertNothingAsync("junipath");

        // Neither the publisher nor somebody who was blocked is told more. A name finds nobody.
        await OpportunitiesApi.PublishedAsync(people, chandra.Client, ("title", "Cedarpath"));
        Assert.Single((await FoundAsync(asha.Client, "cedarpath"))["opportunities"]!.AsArray());
        await DoneAsync(BlockAsync(chandra.Client, asha.Id));
        await AssertNothingAsync("cedarpath");

        async Task AssertNothingAsync(string text)
        {
            var found = await FoundAsync(asha.Client, text);
            Assert.All(Lists, list => Assert.Empty(found[list]!.AsArray()));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = DiscoveryApi.People();
        await DiscoveryProfileApi.AssertClosedAsync(people.Api, client => SearchAsync(client, "walk"),
            ChatApi.ChatScope);

        using var asha = await people.VisibleAsync();
        foreach (var text in new[] { "", "a", "12", "!!", "wa\nlk", new string('a', 101) })
        {
            await RefusedAsync(SearchAsync(asha.Client, text), HttpStatusCode.BadRequest, "invalid_input");
        }

        await RefusedAsync(SearchAsync(asha.Client, "walk", "&area=Kathmandu!"), HttpStatusCode.BadRequest,
            "invalid_input");
        await RefusedAsync(ActivitiesApi.BrowseAsync(asha.Client, "?q=a"), HttpStatusCode.BadRequest, "invalid_input");
        await RefusedAsync(EventsApi.BrowseAsync(asha.Client, "?q=a"), HttpStatusCode.BadRequest, "invalid_input");
        await RefusedAsync(CommunitiesApi.BrowseAsync(asha.Client, "?q=a"), HttpStatusCode.BadRequest, "invalid_input");
        await RefusedAsync(PlacesApi.BrowseAsync(asha.Client, "?q=a"), HttpStatusCode.BadRequest, "invalid_input");
        await RefusedAsync(OpportunitiesApi.BrowseAsync(asha.Client, "?q=a"), HttpStatusCode.BadRequest,
            "invalid_input");

        // Signs that mean something to a search engine are only signs here.
        foreach (var text in new[] { "walk' | !x", "a:* & (b", "\\'walk", "<-> walk" })
        {
            await FoundAsync(asha.Client, text);
        }

        // A feature that is switched off says nothing about itself.
        people.Switches.On.Clear();
        JsonObject closed = await FoundAsync(asha.Client, "walk");
        Assert.All(Lists, list => Assert.Null(closed[list]));
    }
}
