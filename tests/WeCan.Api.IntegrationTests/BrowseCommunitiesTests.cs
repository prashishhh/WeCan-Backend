using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BrowseCommunities: listed communities, the newest first, narrowed by a filter.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowseCommunitiesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();

        const string Area = "np-humla-tajakot";
        var first = await OpenedByStaffAsync(people, asha.Client, ("areaCode", Area));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await OpenedByStaffAsync(people, bikash.Client, ("areaCode", Area), ("scope", "regional"),
            ("visibility", "private"), ("category", "sports"));
        await SentToStaffAsync(chandra.Client, ("areaCode", Area));

        Assert.Equal([second, first], await SeenAsync(deepa.Client, "?area=" + Area));
        Assert.Equal([first], await SeenAsync(deepa.Client, $"?area={Area}&scope=local"));
        Assert.Equal([second], await SeenAsync(deepa.Client, $"?area={Area}&category=sports&category=music"));
        using (var response = await BrowseAsync(deepa.Client, $"?area={Area}&limit=1"))
        {
            var page = await AccountNamesApi.OkAsync(response);
            Assert.Equal(second, page["items"]![0]!["communityId"]!.GetValue<Guid>());
            Assert.Equal([first],
                await SeenAsync(deepa.Client, $"?area={Area}&limit=1&cursor={page["nextCursor"]!.GetValue<string>()}"));
        }

        // A block hides no community, a ban does, and a closed one leaves the list.
        await DoneAsync(BlockAsync(deepa.Client, asha.Id));
        await JoinedAsync(deepa.Client, second);
        await DoneAsync(RemoveAsync(bikash.Client, second, deepa.Id, ban: true));
        Assert.Equal([first], await SeenAsync(deepa.Client, "?area=" + Area));
        await DoneAsync(ActAsync(asha.Client, first, "close"));
        Assert.Empty(await SeenAsync(deepa.Client, "?area=" + Area));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => BrowseAsync(client));
        foreach (var query in new[] { "?scope=planet", "?limit=0", "?cursor=x", "?area=A!", "?category=A!" })
        {
            await RefusedAsync(BrowseAsync(asha.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
