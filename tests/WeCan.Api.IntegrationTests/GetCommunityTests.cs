using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetCommunity: each viewer sees what their place in it allows.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"), ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        var outside = await OpenedAsync(chandra.Client, id);
        Assert.Equal("Be kind. Leave no waste.", outside["rules"]!.GetValue<string>());
        Assert.Null(outside["card"]!["mine"]);
        Assert.Null(outside["waitingRequests"]);
        Assert.Equal(1, (await OpenedAsync(asha.Client, id))["waitingRequests"]!.GetValue<int>());
        Assert.Equal("pending", await CardAsync(bikash.Client, id, "mine"));
        Assert.Null(await CardAsync(bikash.Client, id, "role"));

        await SavedItemsApi.AssertShownAsync("community", id, chandra.Client, asha.Client, OpenedAsync);

        // A hidden owner shows only their display name.
        await DiscoveryProfileApi.VisibilityAsync(asha.Client, false);
        Assert.Null((await OpenedAsync(chandra.Client, id))["owner"]!["username"]);
    }

    [Fact]
    public async Task AnInviteOnlyCommunityNeverShowsAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "invite_only"),
            ("areaCode", "np-dolpa-dolpo-buddha"));
        await ConnectAsync(asha, bikash);
        await NotFoundAsync(CommunitiesApi.GetAsync(bikash.Client, id));
        await NotFoundAsync(ActAsync(bikash.Client, id, "join"));
        await NotFoundAsync(MembersAsync(bikash.Client, id, "?status=accepted"));
        await NotFoundAsync(ReportAsync(bikash.Client, id, targetType: "community"));
        Assert.Empty(await SeenAsync(asha.Client, "?area=np-dolpa-dolpo-buddha"));
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        Assert.Equal("invited", await CardAsync(bikash.Client, id, "mine"));
        await NotFoundAsync(CommunitiesApi.GetAsync(chandra.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => CommunitiesApi.GetAsync(client, Guid.NewGuid()));
        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id, ban: true));
        await NotFoundAsync(CommunitiesApi.GetAsync(bikash.Client, id));
    }
}
