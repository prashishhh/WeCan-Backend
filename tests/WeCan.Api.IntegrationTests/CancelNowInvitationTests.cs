using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CancelNowInvitation: only by its sender, and it stays the one invitation for the session.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CancelNowInvitationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        var invitation = await InvitedAsync(bikash.Client, id);
        await SafetyApi.DoneAsync(AnswerAsync(bikash.Client, invitation, "cancel"));
        await SafetyApi.DoneAsync(AnswerAsync(bikash.Client, invitation, "cancel"));

        Assert.Equal((short)NowInvitationStatus.Cancelled, await InvitationStatusAsync(people, invitation));
        Assert.Empty(await ToldAsync(people, asha.Client));
        Assert.Empty(await ToldAsync(people, bikash.Client));
        Assert.Empty(await ItemsAsync(NowApi.ListAsync(asha.Client)));
        Assert.Empty(await ItemsAsync(NowApi.ListAsync(bikash.Client, "?direction=sent")));

        // Taking it back does not allow another one, so nobody can be disturbed again and again.
        await RefusedAsync(InviteAsync(bikash.Client, id), HttpStatusCode.Conflict, "already_invited");
        await RefusedAsync(AnswerAsync(asha.Client, invitation, "accept"), HttpStatusCode.Conflict,
            "invitation_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => AnswerAsync(client, Guid.NewGuid(), "cancel"),
            ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        var invitation = await InvitedAsync(bikash.Client, id);
        await RefusedAsync(AnswerAsync(asha.Client, invitation, "cancel"), HttpStatusCode.NotFound, "not_found");
        await AcceptedAsync(asha.Client, invitation);
        await RefusedAsync(AnswerAsync(bikash.Client, invitation, "cancel"), HttpStatusCode.Conflict,
            "invitation_closed");
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        await RefusedAsync(AnswerAsync(bikash.Client, invitation, "cancel"), HttpStatusCode.Conflict, "now_ended");

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(AnswerAsync(bikash.Client, invitation, "cancel"), HttpStatusCode.NotFound, "not_found");
    }
}
