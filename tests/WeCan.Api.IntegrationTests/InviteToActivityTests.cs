using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>InviteToActivity: a host asks a connection once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class InviteToActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await ConnectAsync(asha, bikash);
        var id = await PublishedAsync(people, asha.Client, ("visibility", "invite_only"), ("joining", "approval"));
        await NotFoundAsync(ActivitiesApi.GetAsync(bikash.Client, id));
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        Assert.Equal(["activity_invited"], await ToldAsync(people, bikash.Client, id));
        Assert.Equal([bikash.Id], await PeopleOfAsync(asha.Client, id, "invited"));
        Assert.Equal("invited", (await OpenedAsync(bikash.Client, id))["card"]!["mine"]!.GetValue<string>());

        // An invited person needs no second answer of the host.
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, id));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        await ConflictAsync(InviteAsync(asha.Client, id, bikash.Id), "already_member");
    }

    [Fact]
    public async Task ARefusalIsRespectedAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await ConnectAsync(asha, bikash);
        await ConnectAsync(asha, chandra);
        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        await ConflictAsync(InviteAsync(asha.Client, id, bikash.Id), "already_invited");
        await JoinedAsync(chandra.Client, id);
        await ConflictAsync(InviteAsync(asha.Client, id, chandra.Id), "request_already_waiting");

        // The host changes their mind about somebody they refused.
        await DoneAsync(DecideAsync(asha.Client, id, chandra.Id, "decline"));
        await DoneAsync(InviteAsync(asha.Client, id, chandra.Id));
        Assert.Equal("accepted", await JoinedAsync(chandra.Client, id));
    }

    [Fact]
    public async Task ABlockTakesAnInvitationBackAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await ConnectAsync(asha, bikash);
        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(InviteAsync(asha.Client, id, bikash.Id));
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        Assert.Equal((short)ActivityMemberState.Withdrawn, await MemberStateAsync(people, id, bikash.Id));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        await NotFoundAsync(InviteAsync(asha.Client, id, bikash.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => InviteAsync(client, Guid.NewGuid(), Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await ConnectAsync(asha, bikash);
        var draft = await DraftedAsync(people, asha.Client);
        await ConflictAsync(InviteAsync(asha.Client, draft, bikash.Id), "not_published");
        await DoneAsync(ActAsync(asha.Client, draft, "publish"));
        await NotFoundAsync(InviteAsync(asha.Client, draft, chandra.Id));
        await NotFoundAsync(InviteAsync(asha.Client, draft, asha.Id));
        await NotFoundAsync(InviteAsync(bikash.Client, draft, asha.Id));
    }
}
