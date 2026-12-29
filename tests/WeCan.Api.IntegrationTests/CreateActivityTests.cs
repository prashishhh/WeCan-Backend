using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CreateActivity: a checked draft that only its host sees, within a daily limit.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CreateActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client, ("title", "  Sunrise walk "), ("costNote", "Bus fare"));
        var saved = await OpenedAsync(asha.Client, id);
        var card = saved["card"]!;
        Assert.Equal("Sunrise walk", card["title"]!.GetValue<string>());
        Assert.Equal("draft", card["status"]!.GetValue<string>());
        Assert.Equal("host", card["mine"]!.GetValue<string>());
        Assert.Equal("Coffee and tea", card["category"]!["name"]!.GetValue<string>());
        Assert.Equal("np-kaski-pokhara", card["area"]!["code"]!.GetValue<string>());
        Assert.Equal("Asia/Kathmandu", card["timeZone"]!.GetValue<string>());
        Assert.Equal(asha.Id, card["host"]!["userId"]!.GetValue<Guid>());
        Assert.NotNull(card["host"]!["photo"]!["small"]);
        Assert.Equal(1, card["going"]!.GetValue<int>());
        Assert.Equal("Bus fare", saved["costNote"]!.GetValue<string>());
        Assert.Equal("The north gate", saved["meetingPlace"]!.GetValue<string>());
        Assert.Equal("members", saved["placeShownTo"]!.GetValue<string>());
        Assert.Null(saved["conversationId"]);
        await NotFoundAsync(ActivitiesApi.GetAsync(bikash.Client, id));
        await NotFoundAsync(ActAsync(bikash.Client, id, "join"));
    }

    [Fact]
    public async Task AWrongPlanIsRefusedWithItsFieldAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();

        var now = people.Api.Registration.Clock.GetUtcNow();
        (string Field, JsonNode? Value, string Told)[] wrong =
        [
            ("title", " ", "title"), ("title", "Two\nlines", "title"), ("title", new string('a', 81), "title"),
            ("description", new string('a', 1001), "description"), ("category", "no-such-thing", "category"),
            ("areaCode", "np-nowhere", "areaCode"), ("areaCode", "np-kaski", "areaCode"),
            ("startsAt", now.AddMinutes(-1), "time"), ("startsAt", now.AddDays(91), "time"),
            ("endsAt", now.AddDays(17), "time"), ("timeZone", "Nepal", "time"), ("capacity", 1, "capacity"),
            ("capacity", 51, "capacity"), ("joining", "maybe", "joining"), ("visibility", "secret", "visibility"),
            ("meetingPlace", new string('a', 201), "meetingPlace"), ("placeShownTo", "nobody", "placeShownTo"),
            ("costNote", new string('a', 141), "costNote")
        ];
        foreach (var (field, value, told) in wrong)
        {
            using var response = await CreateAsync(asha.Client, Plan(people, (field, value)));
            var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest,
                "invalid_input");
            Assert.Equal(told, problem["field"]!.GetValue<string>());
        }

        (string Field, string Text, string Code)[] texts =
        [
            ("title", "Call 9841234567", "contact_details_not_allowed"),
            ("meetingPlace", "See www.example.com", "contact_details_not_allowed"),
            ("description", "Write to asha@example.com", "contact_details_not_allowed")
        ];
        foreach (var (field, text, code) in texts)
        {
            using var response = await CreateAsync(asha.Client, Plan(people, (field, text)));
            var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, code);
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }

        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.activities WHERE host_id = $1", asha.Id));
    }

    [Fact]
    public async Task TheDailyLimitHoldsAgainstSeveralAtOnceAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 7).Select(_ =>
            CreateAsync(asha.Client, Plan(people))));
        Assert.Equal(ActivityRules.CreatedPerWindow, answers.Count(a => a.StatusCode == HttpStatusCode.Created));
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
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // Several attempts at once, as after an answer that got lost, and one with another text.
        var key = Guid.NewGuid();
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            CreateAsync(asha.Client, Plan(people, ("clientActivityId", key)))));
        Array.ForEach(answers, answer => Assert.Equal(HttpStatusCode.Created, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        var id = await DraftedAsync(people, asha.Client, ("clientActivityId", key), ("title", "Other"));
        Assert.Equal(1, await StaffApi.OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.activities WHERE host_id = $1", asha.Id));
        Assert.NotEqual("Other", (await OpenedAsync(asha.Client, id))["card"]!["title"]!.GetValue<string>());

        // The identifier belongs to one person, and the limit counts what was saved. A repeated one passes it.
        Assert.NotEqual(id, await DraftedAsync(people, bikash.Client, ("clientActivityId", key)));
        for (var more = 1; more < 5; more++)
        {
            await DraftedAsync(people, asha.Client);
        }

        await RefusedAsync(CreateAsync(asha.Client, Plan(people, ("clientActivityId", Guid.NewGuid()))),
            HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(id, await DraftedAsync(people, asha.Client, ("clientActivityId", key)));
        using var response = await CreateAsync(asha.Client, Plan(people, ("clientActivityId", Guid.Empty)));
        var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Equal("clientActivityId", problem["field"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => CreateAsync(client, Plan(people)));
        using var newcomer = await people.HiddenAsync();
        using var refused = await CreateAsync(newcomer.Client, Plan(people));
        var problem = await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Conflict,
            "profile_incomplete");
        Assert.Equal(["intents", "interests", "area", "bio"], DiscoveryProfileApi.Strings(problem["missing"]));
    }
}
