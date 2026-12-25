using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>InviteToCommunity: an owner or admin asks a connection, and a refusal is respected.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class InviteToCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await ConnectAsync(asha, bikash);
        await ConnectAsync(bikash, chandra);
        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "invite_only"), ("joining", "approval"));
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        Assert.Equal(["community_invited"], await ToldAsync(people, bikash.Client, id));
        Assert.Equal([bikash.Id], await PeopleOfAsync(asha.Client, id, "invited"));
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, id));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        await ConflictAsync(InviteAsync(asha.Client, id, bikash.Id), "already_member");

        // An admin invites their own connections, and nobody else's.
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await NotFoundAsync(InviteAsync(asha.Client, id, chandra.Id));
        await DoneAsync(InviteAsync(bikash.Client, id, chandra.Id));
        await DoneAsync(ActAsync(chandra.Client, id, "leave"));
        await NotFoundAsync(CommunitiesApi.GetAsync(chandra.Client, id));
        await ConflictAsync(InviteAsync(bikash.Client, id, chandra.Id), "already_invited");
        people.Api.Registration.Clock.Advance(CommunityRules.AskAgainAfter);
        using var later = await people.AgainAsync(bikash);
        await DoneAsync(InviteAsync(later.Client, id, chandra.Id));
    }

    [Fact]
    public async Task AnInvitationLiftsABanAndABlockEndsAnInvitationAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await ConnectAsync(asha, bikash);
        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id, ban: true));
        Assert.Equal([bikash.Id], await PeopleOfAsync(asha.Client, id, "banned"));
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        Assert.Equal("invited", await CardAsync(bikash.Client, id, "mine"));
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        Assert.Equal("4 1", await StandingAsync(id, bikash.Id));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        await NotFoundAsync(InviteAsync(asha.Client, id, bikash.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => InviteAsync(client, Guid.NewGuid(), Guid.NewGuid()));
        await AssertNeedsRoleAsync(people, ownerOnly: false, InviteAsync);
        await ConnectAsync(asha, bikash);
        var id = await DraftedAsync(asha.Client);
        await ConflictAsync(InviteAsync(asha.Client, id, bikash.Id), "not_open");
    }
}
