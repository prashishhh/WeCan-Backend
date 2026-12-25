using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BrowseOpportunities: open listings, filtered, the newest first.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowseOpportunitiesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var newcomer = await people.HiddenAsync();

        const string Area = "np-bajura-himali";
        var first = await PublishedAsync(people, asha.Client, ("areaCode", Area));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await PublishedAsync(people, bikash.Client, ("areaCode", Area), ("category", "study"),
            ("workArrangement", "both"), ("skills", new JsonArray("teaching")));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        var third = await PublishedAsync(people, bikash.Client, ("areaCode", Area), ("workArrangement", "remote"),
            ("skills", null));
        await DraftedAsync(bikash.Client, ("areaCode", Area));

        foreach (var (query, expected) in new (string, Guid[])[]
                 {
                     ("", [third, second, first]), ("&category=study&category=networking", [second]),
                     ("&skill=teaching&skill=writing", [second, first]), ("&skill=cooking", []),
                     ("&workArrangement=in_person", [second, first]), ("&workArrangement=remote", [third, second]),
                     ("&workArrangement=both", [second])
                 })
        {
            Assert.Equal(expected, await SeenAsync(newcomer.Client, $"?area={Area}{query}"));
        }

        using var response = await BrowseAsync(newcomer.Client, $"?area={Area}&limit=2");
        var page = await AccountNamesApi.OkAsync(response);
        Assert.Equal(2, page["items"]!.AsArray().Count);
        Assert.Equal([first], await SeenAsync(newcomer.Client,
            $"?area={Area}&limit=2&cursor={page["nextCursor"]!.GetValue<string>()}"));
        await DoneAsync(ActAsync(bikash.Client, second, "close"));
        // A change that waits hides nothing.
        Assert.True(await ChangedAsync(bikash.Client, third, ("areaCode", Area), ("title", "Another text")));
        Assert.Equal([third, first], await SeenAsync(newcomer.Client, $"?area={Area}"));
    }

    [Fact]
    public async Task ABlockHidesItBothWaysAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        const string Area = "np-bajhang-saipal";
        await PublishedAsync(people, asha.Client, ("areaCode", Area));
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await DoneAsync(BlockAsync(chandra.Client, asha.Id));
        Assert.Empty(await SeenAsync(bikash.Client, $"?area={Area}"));
        Assert.Empty(await SeenAsync(chandra.Client, $"?area={Area}"));
        Assert.Single(await SeenAsync(asha.Client, $"?area={Area}"));
    }

    [Fact]
    public async Task ACommunitySharesTheListingsOfItsMembersAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var community = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await RefusedAsync(CreateAsync(bikash.Client, Listing(("communityId", community))), HttpStatusCode.BadRequest,
            "invalid_input");
        await CommunitiesApi.JoinedAsync(bikash.Client, community);
        var id = await PublishedAsync(people, bikash.Client, ("communityId", community));
        var draft = await DraftedAsync(bikash.Client, ("communityId", community));
        Assert.Equal([id], await SeenAsync(chandra.Client, $"?community={community}"));
        Assert.Equal(community,
            (await OpenedAsync(chandra.Client, id))["card"]!["community"]!["communityId"]!.GetValue<Guid>());

        // Without its publisher in the community, the listing is not one of the community any more.
        await DoneAsync(CommunitiesApi.ActAsync(bikash.Client, community, "leave"));
        Assert.Empty(await SeenAsync(chandra.Client, $"?community={community}"));
        Assert.Null((await OpenedAsync(chandra.Client, id))["card"]!["community"]);
        await ConflictAsync(ActAsync(bikash.Client, draft, "publish"), "not_in_community");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => BrowseAsync(client));
        using var newcomer = await people.HiddenAsync();
        foreach (var query in new[] { "?limit=0", "?cursor=x", "?category=A!", "?skill=A!", "?area=A!",
            "?workArrangement=office" })
        {
            await RefusedAsync(BrowseAsync(newcomer.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
