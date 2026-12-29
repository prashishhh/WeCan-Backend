using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Events;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CreateEvent: a checked draft that only its organizer sees, within a daily limit.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CreateEventTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client, ("title", "  Lake  day "));
        var saved = await OpenedAsync(asha.Client, id);
        var card = saved["card"]!;
        Assert.Equal("draft", card["status"]!.GetValue<string>());
        Assert.Equal("organizer", card["mine"]!.GetValue<string>());
        Assert.Equal("public", card["visibility"]!.GetValue<string>());
        Assert.Equal("Coffee and tea", card["category"]!["name"]!.GetValue<string>());
        Assert.Equal("np-kaski-pokhara", card["area"]!["code"]!.GetValue<string>());
        Assert.Equal(asha.Id, card["organizer"]!["userId"]!.GetValue<Guid>());
        Assert.Equal((0, 10, true), (card["registered"]!.GetValue<int>(), card["capacity"]!.GetValue<int>(),
            card["isOnline"]!.GetValue<bool>()));
        Assert.Equal(card["startsAt"]!.GetValue<DateTimeOffset>(),
            card["registrationEndsAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal("The boat house", saved["venue"]!.GetValue<string>());
        Assert.Equal(Link, saved["onlineLink"]!.GetValue<string>());
        Assert.Null(saved["refusal"]);
        await NotFoundAsync(EventsApi.GetAsync(bikash.Client, id));
        await NotFoundAsync(RegisterAsync(bikash.Client, id));

        var online = await DraftedAsync(people, asha.Client, ("venue", null));
        Assert.Null((await OpenedAsync(asha.Client, online))["venue"]);
        var there = await DraftedAsync(people, asha.Client, ("onlineLink", null));
        Assert.Equal("false", await CardAsync(asha.Client, there, "isOnline"));
    }

    [Fact]
    public async Task AWrongPlanIsRefusedWithItsFieldAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var now = people.Api.Registration.Clock.GetUtcNow();
        (string Field, JsonNode? Value, string Told)[] wrong =
        [
            ("title", " ", "title"), ("title", "Two\nlines", "title"), ("title", new string('a', 81), "title"),
            ("description", new string('a', 2001), "description"), ("category", "no-such-thing", "category"),
            ("areaCode", "np-nowhere", "areaCode"), ("startsAt", now.AddMinutes(-1), "time"),
            ("startsAt", now.AddDays(181), "time"), ("endsAt", now.AddDays(17), "time"), ("timeZone", "Nepal", "time"),
            ("capacity", 0, "capacity"), ("capacity", 1001, "capacity"), ("visibility", "invite_only", "visibility"),
            ("visibility", "community", "communityId"), ("communityId", Guid.NewGuid(), "communityId"),
            ("venue", new string('a', 201), "venue"), ("onlineLink", "http://meet.example.com", "onlineLink"),
            ("onlineLink", "javascript:alert(1)", "onlineLink"),
            ("onlineLink", "https://asha:secret@example.com/", "onlineLink"),
            ("registrationEndsAt", now.AddDays(3), "registrationEndsAt"),
            ("registrationEndsAt", now.AddMinutes(-1), "registrationEndsAt")
        ];
        foreach (var (field, value, told) in wrong)
        {
            using var response = await CreateAsync(asha.Client, Plan(people, (field, value)));
            var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest,
                "invalid_input");
            Assert.Equal(told, problem["field"]!.GetValue<string>());
        }

        await RefusedAsync(CreateAsync(asha.Client, Plan(people, ("venue", null), ("onlineLink", null))),
            HttpStatusCode.BadRequest, "invalid_input");
        foreach (var (field, text) in new[] { ("title", "Call 9841234567"), ("venue", "See www.example.com") })
        {
            using var response = await CreateAsync(asha.Client, Plan(people, (field, text)));
            var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest,
                "contact_details_not_allowed");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }

        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.events WHERE organizer_id = $1", asha.Id));
    }

    [Fact]
    public async Task TheDailyLimitHoldsAgainstSeveralAtOnceAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CreateAsync(asha.Client, Plan(people))));
        Assert.True(answers.Count(a => a.StatusCode == HttpStatusCode.Created) == EventRules.CreatedPerWindow,
            string.Join('\n', await Task.WhenAll(answers.Select(async answer =>
                $"{(int)answer.StatusCode} {await answer.Content.ReadAsStringAsync()}"))));
        foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.Created))
        {
            await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
            Assert.Equal(TimeSpan.FromHours(24), refused.Headers.RetryAfter!.Delta);
        }

        Array.ForEach(answers, answer => answer.Dispose());
        people.Api.Registration.Clock.Advance(TimeSpan.FromHours(24));
        using var later = await people.AgainAsync(asha);
        await DraftedAsync(people, later.Client);
    }

    [Fact]
    public async Task SendingADraftAgainSavesItOnceAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // Several attempts at once, as after an answer that got lost, and one with another text.
        var key = Guid.NewGuid();
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            CreateAsync(asha.Client, Plan(people, ("clientEventId", key)))));
        Array.ForEach(answers, answer => Assert.Equal(HttpStatusCode.Created, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        var id = await DraftedAsync(people, asha.Client, ("clientEventId", key), ("title", "Other"));
        Assert.Equal(1, await StaffApi.OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.events WHERE organizer_id = $1", asha.Id));
        Assert.NotEqual("Other", (await OpenedAsync(asha.Client, id))["card"]!["title"]!.GetValue<string>());

        // The identifier belongs to one person, and the limit counts what was saved. A repeated one passes it.
        Assert.NotEqual(id, await DraftedAsync(people, bikash.Client, ("clientEventId", key)));
        for (var more = 1; more < 3; more++)
        {
            await DraftedAsync(people, asha.Client);
        }

        await RefusedAsync(CreateAsync(asha.Client, Plan(people, ("clientEventId", Guid.NewGuid()))),
            HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(id, await DraftedAsync(people, asha.Client, ("clientEventId", key)));
        using var response = await CreateAsync(asha.Client, Plan(people, ("clientEventId", Guid.Empty)));
        var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Equal("clientEventId", problem["field"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => CreateAsync(client, Plan(people)));
        using var newcomer = await people.HiddenAsync();
        await ConflictAsync(CreateAsync(newcomer.Client, Plan(people)), "profile_incomplete");
    }
}
