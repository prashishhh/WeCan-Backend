using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CloseCommunity: it ends for everyone and stays readable for its members.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CloseCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();

        await ConnectAsync(asha, deepa);
        var id = await OpenedByStaffAsync(people, asha.Client, ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(AnswerAsync(asha.Client, id, bikash.Id, "accept"));
        await JoinedAsync(chandra.Client, id);
        await DoneAsync(InviteAsync(asha.Client, id, deepa.Id));
        Assert.Contains("community_requested", await ToldAsync(people, asha.Client, id));
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await DoneAsync(ActAsync(asha.Client, id, "close"));

        Assert.Equal("closed", await CardAsync(bikash.Client, id, "status"));
        Assert.Equal(2, (await PeopleOfAsync(bikash.Client, id)).Length);
        await NotFoundAsync(CommunitiesApi.GetAsync(chandra.Client, id));
        await NotFoundAsync(CommunitiesApi.GetAsync(deepa.Client, id));
        Assert.DoesNotContain("community_requested", await ToldAsync(people, asha.Client, id));
        Assert.Empty(await ToldAsync(people, deepa.Client, id));
        await ConflictAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"), "community_closed");
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await NotFoundAsync(CommunitiesApi.GetAsync(bikash.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "close"));
        await AssertNeedsRoleAsync(people, ownerOnly: true, (client, id, _) => ActAsync(client, id, "close"));
    }
}
