using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CreateCommunity: a checked draft that only its owner sees, one a day.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CreateCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(asha.Client, ("name", "  Lakeside   walkers "), ("joining", "approval"));
        var opened = await OpenedAsync(asha.Client, id);
        var card = opened["card"]!;
        Assert.Equal("draft", card["status"]!.GetValue<string>());
        Assert.Equal("np-kaski-pokhara", card["area"]!["code"]!.GetValue<string>());
        Assert.Equal("owner", card["role"]!.GetValue<string>());
        Assert.Equal(1, card["members"]!.GetValue<int>());
        Assert.Equal(asha.Id, opened["owner"]!["userId"]!.GetValue<Guid>());
        Assert.Null(opened["refusal"]);
        await NotFoundAsync(CommunitiesApi.GetAsync(bikash.Client, id));
        await NotFoundAsync(ActAsync(bikash.Client, id, "join"));
    }

    [Fact]
    public async Task AreaFollowsTheScopeAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        foreach (var (scope, area) in new (string, string?)[]
            { ("local", null), ("global", "np-kaski-pokhara"), ("local", "np-kaski"), ("regional", "np-kaski") })
        {
            await InvalidAsync(CreateAsync(asha.Client, Plan(("scope", scope), ("areaCode", area))), "areaCode");
        }

        await DraftedAsync(asha.Client, ("scope", "regional"), ("areaCode", null));
        var worldwide = await DraftedAsync(bikash.Client, ("scope", "global"), ("areaCode", null));
        Assert.Null((await OpenedAsync(bikash.Client, worldwide))["card"]!["area"]);
    }

    [Fact]
    public async Task OneNewCommunityADayAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CreateAsync(asha.Client, Plan())));
        Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.Created));
        Assert.All(answers.Where(answer => answer.StatusCode != HttpStatusCode.Created),
            answer => Assert.Equal(HttpStatusCode.TooManyRequests, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());

        // Closing the first one does not make room for another.
        var first = await StaffApi.OwnerScalarAsync<Guid>("SELECT id FROM wecan.communities WHERE founder_id = $1",
            asha.Id);
        await DoneAsync(ActAsync(asha.Client, first, "leave"));
        await RefusedAsync(CreateAsync(asha.Client, Plan()), HttpStatusCode.TooManyRequests, "rate_limited");
        people.Api.Registration.Clock.Advance(CommunityRules.Window);
        using var again = await people.AgainAsync(asha);
        await DraftedAsync(again.Client);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        await AssertGuardedAsync(people, client => CreateAsync(client, Plan()));
        using var hidden = await people.HiddenAsync();
        await ConflictAsync(CreateAsync(hidden.Client, Plan()), "profile_incomplete");
        using var asha = await people.VisibleAsync();
        foreach (var (field, value) in new (string, JsonNode?)[]
            {
                ("name", " "), ("name", "Two\nlines"), ("name", new string('a', CommunityRules.NameMaxLength + 1)),
                ("description", ""), ("rules", new string('a', CommunityRules.RulesMaxLength + 1)),
                ("category", "no-such-thing"), ("scope", "planet"), ("visibility", "secret"), ("joining", "maybe")
            })
        {
            await InvalidAsync(CreateAsync(asha.Client, Plan((field, value))), field);
        }

        await RefusedAsync(CreateAsync(asha.Client, Plan(("rules", "Call me on 9841234567"))),
            HttpStatusCode.BadRequest, "contact_details_not_allowed");
        await RefusedAsync(CreateAsync(asha.Client, Plan(("extra", 1))), HttpStatusCode.BadRequest, "invalid_input");
    }

    private static async Task InvalidAsync(Task<HttpResponseMessage> call, string field)
    {
        using var response = await call;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(field, (await RegistrationApi.ReadObjectAsync(response))["field"]!.GetValue<string>());
    }
}
