using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Activities that belong to a community.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CommunityActivityTests
{
    private static ConnectionsApi People()
    {
        var people = ActivitiesApi.People();
        people.Switches.On.Add(DiscoveryFeature.Communities);
        return people;
    }

    [Fact]
    public async Task ThePageOfACommunityShowsItsMembersMoreAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        const string Area = "np-humla-simkot";
        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        var forAll = await PublishedAsync(people, bikash.Client, ("communityId", id), ("areaCode", Area));
        var forMembers = await PublishedAsync(people, bikash.Client, ("communityId", id), ("areaCode", Area),
            ("visibility", "community"), ("category", "music"));
        Assert.Equal(new[] { forAll, forMembers }.Order(), (await SeenAsync(asha.Client, $"?community={id}")).Order());
        Assert.Equal([forMembers], await SeenAsync(asha.Client, $"?community={id}&category=music"));
        Assert.Equal([forAll], await SeenAsync(chandra.Client, $"?community={id}"));
        Assert.Equal([forAll], await SeenAsync(asha.Client, $"?area={Area}"));
        Assert.Equal("Lakeside walkers",
            (await OpenedAsync(chandra.Client, forAll))["card"]!["community"]!["name"]!.GetValue<string>());
        Assert.Equal("community", (await OpenedAsync(asha.Client, forMembers))["card"]!["visibility"]!.GetValue<string>());
        await RefusedAsync(GetAsync(chandra.Client, forMembers), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(ActAsync(chandra.Client, forMembers, "join"), HttpStatusCode.NotFound, "not_found");
        Assert.Equal("accepted", await JoinedAsync(asha.Client, forMembers));

        // Without its host in the community, the plan is not one of the community any more.
        await DoneAsync(CommunitiesApi.RemoveAsync(asha.Client, id, bikash.Id));
        Assert.Empty(await SeenAsync(asha.Client, $"?community={id}"));
        Assert.Null((await OpenedAsync(chandra.Client, forAll))["card"]!["community"]);
        Assert.NotNull(await OpenedAsync(asha.Client, forMembers));
    }

    [Fact]
    public async Task ACommunityThatTheCallerMayNotSeeIsNeverNamedAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client, ("visibility", "invite_only"));
        var plan = await PublishedAsync(people, asha.Client, ("communityId", id));
        Assert.Null((await OpenedAsync(bikash.Client, plan))["card"]!["community"]);
        Assert.Empty(await SeenAsync(bikash.Client, $"?community={id}"));
        Assert.Empty(await SeenAsync(bikash.Client, $"?community={Guid.NewGuid()}"));
        Assert.Equal([plan], await SeenAsync(asha.Client, $"?community={id}"));
    }

    [Fact]
    public async Task OnlyMembersMakePlansForACommunityAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        foreach (var changes in new (string, JsonNode?)[][]
                 {
                     [("communityId", id)], [("communityId", Guid.NewGuid())], [("visibility", "community")]
                 })
        {
            await RefusedAsync(CreateAsync(bikash.Client, Plan(people, changes)), HttpStatusCode.BadRequest,
                "invalid_input");
        }

        await RefusedAsync(CreateAsync(asha.Client, Plan(people, ("communityId", id), ("visibility", "invite_only"))),
            HttpStatusCode.BadRequest, "invalid_input");
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        var draft = await DraftedAsync(people, bikash.Client, ("communityId", id));
        var open = await PublishedAsync(people, bikash.Client, ("communityId", id));
        await DoneAsync(CommunitiesApi.ActAsync(bikash.Client, id, "leave"));
        await RefusedAsync(ActAsync(bikash.Client, draft, "publish"), HttpStatusCode.Conflict, "not_in_community");

        // What names the community already can still be corrected, or taken out of it.
        await DoneAsync(UpdateAsync(bikash.Client, open, Plan(people, ("communityId", id), ("title", "Later walk"))));
        await DoneAsync(UpdateAsync(bikash.Client, draft, Plan(people)));
        await DoneAsync(ActAsync(bikash.Client, draft, "publish"));
        await RefusedAsync(UpdateAsync(bikash.Client, draft, Plan(people, ("communityId", id))),
            HttpStatusCode.BadRequest, "invalid_input");
    }
}
