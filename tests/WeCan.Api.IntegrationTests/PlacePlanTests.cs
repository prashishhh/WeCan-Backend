using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Activities and events at a place: choosing it, its page, and what happens when it leaves the list.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PlacePlanTests
{
    private const string Kathmandu = "np-kathmandu-kathmandu";
    private const string CafeText = "Himalayan Java, Tridevi Marg, Kathmandu";

    [Fact]
    public async Task ThePageOfAPlaceShowsOnlyWhatEverybodyMayKnowAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1), Cafe(2, "Other"));
        var id = await IdAsync(1);
        using var asha = await api.People.VisibleAsync();
        using var bikash = await api.People.VisibleAsync();

        var open = await ActivitiesApi.PublishedAsync(api.People, asha.Client,
            At(id, "meetingPlace", ("placeShownTo", "everyone")));
        var secret = await ActivitiesApi.PublishedAsync(api.People, asha.Client, At(id, "meetingPlace"));
        await ActivitiesApi.PublishedAsync(api.People, asha.Client,
            At(id, "meetingPlace", ("placeShownTo", "everyone"), ("visibility", "invite_only")));
        var gathering = await EventsApi.PublishedAsync(api.People, asha.Client, At(id, "venue"));
        await EventsApi.PublishedAsync(api.People, asha.Client, At(await IdAsync(2), "venue"));

        Assert.Equal([open], await ActivitiesApi.SeenAsync(bikash.Client, $"?place={id}"));
        Assert.Equal([gathering], await EventsApi.SeenAsync(bikash.Client, $"?place={id}"));
        var activity = await ActivitiesApi.OpenedAsync(bikash.Client, open);
        Assert.Equal(id, activity["placeId"]!.GetValue<Guid>());
        Assert.Equal(CafeText, activity["meetingPlace"]!.GetValue<string>());
        Assert.Equal(id, (await EventsApi.OpenedAsync(bikash.Client, gathering))["placeId"]!.GetValue<Guid>());

        // A meeting place that only members see gives away neither its text nor its page.
        var hidden = await ActivitiesApi.OpenedAsync(bikash.Client, secret);
        Assert.True(hidden["hasMeetingPlace"]!.GetValue<bool>());
        Assert.Null(hidden["meetingPlace"]);
        Assert.Null(hidden["placeId"]);
        Assert.Equal("accepted", await ActivitiesApi.JoinedAsync(bikash.Client, secret));
        Assert.Equal(id, (await ActivitiesApi.OpenedAsync(bikash.Client, secret))["placeId"]!.GetValue<Guid>());
        Assert.Equal([open], await ActivitiesApi.SeenAsync(bikash.Client, $"?place={id}"));
    }

    [Fact]
    public async Task APlaceHasToBeListedAndInTheAreaAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        using var asha = await api.People.VisibleAsync();
        await WrongAsync(("placeId", Guid.NewGuid()));
        await WrongAsync(("areaCode", "np-kaski-pokhara"));

        // What the host wrote about the place stays.
        var draft = await ActivitiesApi.DraftedAsync(api.People, asha.Client,
            At(id, "meetingPlace", ("meetingPlace", "The roof of Himalayan Java")));
        Assert.Equal("The roof of Himalayan Java",
            (await ActivitiesApi.OpenedAsync(asha.Client, draft))["meetingPlace"]!.GetValue<string>());
        using var staff = await StaffAsync(api.People.Api);
        await DoneAsync(HideAsync(staff.Client, id));
        await WrongAsync();

        async Task WrongAsync(params (string Name, JsonNode? Value)[] changes)
        {
            using var activity = await ActivitiesApi.CreateAsync(asha.Client,
                ActivitiesApi.Plan(api.People, At(id, "meetingPlace", changes)));
            await AssertPlaceAsync(activity);
            using var gathering = await EventsApi.CreateAsync(asha.Client,
                EventsApi.Plan(api.People, At(id, "venue", changes)));
            await AssertPlaceAsync(gathering);
        }

        static async Task AssertPlaceAsync(HttpResponseMessage response) => Assert.Equal("placeId",
            (await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input"))
                ["field"]!.GetValue<string>());
    }

    [Fact]
    public async Task HostsLearnThatTheirPlaceIsGoneAndKeepTheirPlanAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1), Cafe(2, "Beans"));
        var id = await IdAsync(1);
        using var asha = await api.People.VisibleAsync();
        using var bikash = await api.People.VisibleAsync();
        var activity = await ActivitiesApi.PublishedAsync(api.People, asha.Client,
            At(id, "meetingPlace", ("placeShownTo", "everyone")));
        var gathering = await EventsApi.PublishedAsync(api.People, asha.Client, At(id, "venue"));
        var draft = await ActivitiesApi.DraftedAsync(api.People, asha.Client, At(id, "meetingPlace"));
        var eventDraft = await EventsApi.DraftedAsync(api.People, asha.Client, At(id, "venue"));
        await ActivitiesApi.JoinedAsync(bikash.Client, activity);

        using var staff = await StaffAsync(api.People.Api);
        await DoneAsync(HideAsync(staff.Client, id));
        Assert.Equal(["activity_place_hidden"], await ToldAsync(asha.Client, activity));
        Assert.Contains("event_place_hidden", await ToldAsync(asha.Client, gathering));
        Assert.Empty(await ToldAsync(asha.Client, draft));
        Assert.Empty(await ToldAsync(bikash.Client, activity));

        // The text stays, without a link to a page that is gone.
        var seen = await ActivitiesApi.OpenedAsync(bikash.Client, activity);
        Assert.Equal((CafeText, true), (seen["meetingPlace"]!.GetValue<string>(), seen["placeId"] is null));
        var venue = await EventsApi.OpenedAsync(bikash.Client, gathering);
        Assert.Equal((CafeText, true), (venue["venue"]!.GetValue<string>(), venue["placeId"] is null));
        await ActivitiesApi.ConflictAsync(ActivitiesApi.ActAsync(asha.Client, draft, "publish"), "place_not_listed");
        await EventsApi.ConflictAsync(EventsApi.ActAsync(asha.Client, eventDraft, "publish"), "place_not_listed");

        // The host can still change the title, and then choose another place, of which the members hear.
        var plan = ActivitiesApi.Plan(api.People, At(id, "meetingPlace", ("meetingPlace", CafeText), ("title", "Tea")));
        plan["startsAt"] = seen["card"]!["startsAt"]!.DeepClone();
        plan["endsAt"] = seen["card"]!["endsAt"]!.DeepClone();
        await DoneAsync(ActivitiesApi.UpdateAsync(asha.Client, activity, plan));
        Assert.Empty(await ToldAsync(bikash.Client, activity));
        var other = await IdAsync(2);
        plan["placeId"] = other;
        plan["meetingPlace"] = null;
        await DoneAsync(ActivitiesApi.UpdateAsync(asha.Client, activity, plan));
        Assert.Equal(["activity_changed"], await ToldAsync(bikash.Client, activity));
        Assert.Equal(other, (await ActivitiesApi.OpenedAsync(bikash.Client, activity))["placeId"]!.GetValue<Guid>());

        Task<string[]> ToldAsync(HttpClient client, Guid plan) => ActivitiesApi.ToldAsync(api.People, client, plan);
    }

    [Fact]
    public async Task StaffLookAtALostPlaceOfAComingPlanAsync()
    {
        await ModerationApi.EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1), Cafe(2), Cafe(3), Cafe(4), Cafe(5), Cafe(6), Cafe(7));
        var (first, second) = (await IdAsync(1), await IdAsync(2));
        using var asha = await api.People.VisibleAsync();
        var start = api.People.Api.Registration.Clock.GetUtcNow().AddDays(20);
        (string, JsonNode?)[] later = [("startsAt", start), ("endsAt", start.AddHours(2))];
        var activity = await ActivitiesApi.PublishedAsync(api.People, asha.Client, At(first, "meetingPlace", later));
        await EventsApi.PublishedAsync(api.People, asha.Client, At(second, "venue", later));
        using var staff = await StaffAsync(api.People.Api);
        await api.RefreshAsync(staff, Cafe(3), Cafe(4), Cafe(5), Cafe(6), Cafe(7));
        Assert.Equal(new[] { first, second }.Order(), (await WaitingAsync(staff.Client)).Order());

        // Losing it is no decision yet, so the host hears of it only when staff hide it.
        using var again = await api.People.AgainAsync(asha);
        Assert.Empty(await ActivitiesApi.ToldAsync(api.People, again.Client, activity));
        await DoneAsync(HideAsync(staff.Client, first));
        Assert.Equal(["activity_place_hidden"], await ActivitiesApi.ToldAsync(api.People, again.Client, activity));
        Assert.Equal([second], await WaitingAsync(staff.Client));
    }

    [Fact]
    public async Task APlanAndADecisionOfStaffTakeTurnsAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync([.. Enumerable.Range(1, 6).Select(number => Cafe(number))]);
        using var asha = await api.People.VisibleAsync();
        using var staff = await StaffAsync(api.People.Api);
        for (var number = 1; number <= 5; number++)
        {
            var id = await IdAsync(number);
            var draft = await ActivitiesApi.DraftedAsync(api.People, asha.Client, At(id, "meetingPlace"));
            var publishing = ActivitiesApi.ActAsync(asha.Client, draft, "publish");
            await DoneAsync(HideAsync(staff.Client, id));
            using var published = await publishing;

            // Either the draft stayed a draft, or its host was told. Nobody is left without a word.
            var told = await ActivitiesApi.ToldAsync(api.People, asha.Client, draft);
            Assert.Equal(published.StatusCode is HttpStatusCode.NoContent ? ["activity_place_hidden"] : [], told);
        }
    }

    /// <summary>A plan in Kathmandu at a place, whose name and address stand for the text.</summary>
    private static (string Name, JsonNode? Value)[] At(Guid placeId, string text,
        params (string Name, JsonNode? Value)[] changes) =>
        [("areaCode", Kathmandu), ("placeId", placeId), (text, null),
            .. changes.Select(change => (change.Name, change.Value?.DeepClone()))];
}
