using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CreateOpportunity: a checked draft that only its publisher sees, within a daily limit.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CreateOpportunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(asha.Client, ("title", "  Photographer "),
            ("skills", new JsonArray("writing", "photography", "writing")));
        var saved = await OpenedAsync(asha.Client, id);
        var card = saved["card"]!;
        Assert.Equal(("Photographer", "draft", "in_person"), (card["title"]!.GetValue<string>(),
            card["status"]!.GetValue<string>(), card["workArrangement"]!.GetValue<string>()));
        Assert.Equal("Project collaboration", card["category"]!["name"]!.GetValue<string>());
        Assert.Equal(["Photography", "Writing"],
            card["skills"]!.AsArray().Select(skill => skill!["name"]!.GetValue<string>()));
        Assert.Equal("np-kaski-pokhara", card["area"]!["code"]!.GetValue<string>());
        Assert.Equal(asha.Id, card["publisher"]!["userId"]!.GetValue<Guid>());
        Assert.True(card["isMine"]!.GetValue<bool>());
        Assert.Null(card["publishedAt"]);
        Assert.Null(card["closesAt"]);
        Assert.Null(saved["deadline"]);
        await NotFoundAsync(OpportunitiesApi.GetAsync(bikash.Client, id));

        // Remote work needs neither an area nor a skill.
        var deadline = people.Api.Registration.Clock.GetUtcNow().AddDays(180);
        var remote = (await OpenedAsync(asha.Client, await DraftedAsync(asha.Client, ("workArrangement", "remote"),
            ("areaCode", null), ("skills", null), ("deadline", deadline))))["card"]!;
        Assert.Null(remote["area"]);
        Assert.Empty(remote["skills"]!.AsArray());
        Assert.Equal(deadline, remote["closesAt"]!.GetValue<DateTimeOffset>(), TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task AWrongListingIsRefusedWithItsFieldAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var now = people.Api.Registration.Clock.GetUtcNow();
        (string Field, JsonNode? Value)[] wrong =
        [
            ("title", " "), ("title", "Two\nlines"), ("title", new string('a', 81)),
            ("description", new string('a', 2001)), ("category", "paid-job"), ("workArrangement", "Remote"),
            ("skills", new JsonArray("photography", "no-such-skill")), ("skills", new JsonArray("A!")),
            ("areaCode", "np-nowhere"), ("areaCode", null), ("deadline", now.AddMinutes(-1)),
            ("deadline", now.AddDays(181)), ("communityId", Guid.NewGuid())
        ];
        foreach (var (field, value) in wrong)
        {
            using var response = await CreateAsync(asha.Client, Listing((field, value)));
            var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest,
                "invalid_input");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }

        foreach (var (field, text) in new[] { ("title", "Call 9841234567"), ("description", "See www.example.com") })
        {
            using var response = await CreateAsync(asha.Client, Listing((field, text)));
            var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest,
                "contact_details_not_allowed");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }

        await RefusedAsync(CreateAsync(asha.Client, Listing(("workArrangement", "both"), ("areaCode", null))),
            HttpStatusCode.BadRequest, "invalid_input");
        await RefusedAsync(CreateAsync(asha.Client, Listing(("description", "What a muji project"))),
            HttpStatusCode.BadRequest, "text_not_allowed");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.opportunities WHERE publisher_id = $1", asha.Id));
    }

    [Fact]
    public async Task TheDailyLimitHoldsAgainstSeveralAtOnceAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CreateAsync(asha.Client, Listing())));
        Assert.Equal(OpportunityRules.CreatedPerWindow, answers.Count(a => a.StatusCode == HttpStatusCode.Created));
        foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.Created))
        {
            await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
            Assert.Equal(TimeSpan.FromHours(24), refused.Headers.RetryAfter!.Delta);
        }

        Array.ForEach(answers, answer => answer.Dispose());
        people.Api.Registration.Clock.Advance(TimeSpan.FromHours(24));
        using var later = await people.AgainAsync(asha);
        await DraftedAsync(later.Client);
    }

    [Fact]
    public async Task SendingADraftAgainSavesItOnceAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // Several attempts at once, as after an answer that got lost, and one with another text.
        var key = Guid.NewGuid();
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            CreateAsync(asha.Client, Listing(("clientOpportunityId", key)))));
        Array.ForEach(answers, answer => Assert.Equal(HttpStatusCode.Created, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        var id = await DraftedAsync(asha.Client, ("clientOpportunityId", key), ("title", "Other"));
        Assert.Equal(1, await StaffApi.OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.opportunities WHERE publisher_id = $1", asha.Id));
        Assert.NotEqual("Other", (await OpenedAsync(asha.Client, id))["card"]!["title"]!.GetValue<string>());

        // The identifier belongs to one person, and the limit counts what was saved. A repeated one passes it.
        Assert.NotEqual(id, await DraftedAsync(bikash.Client, ("clientOpportunityId", key)));
        for (var more = 1; more < 3; more++)
        {
            await DraftedAsync(asha.Client);
        }

        await RefusedAsync(CreateAsync(asha.Client, Listing(("clientOpportunityId", Guid.NewGuid()))),
            HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(id, await DraftedAsync(asha.Client, ("clientOpportunityId", key)));
        using var response = await CreateAsync(asha.Client, Listing(("clientOpportunityId", Guid.Empty)));
        var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Equal("clientOpportunityId", problem["field"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => CreateAsync(client, Listing()));
        using var newcomer = await people.HiddenAsync();
        await ConflictAsync(CreateAsync(newcomer.Client, Listing()), "profile_incomplete");
    }
}
