using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CancelNowInvitation: only by its sender, also after it was accepted, and it stays the one for the session.</summary>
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

    // Someone who cannot come after all says so, and the publisher decides whether to show the session again (C51).
    [Fact]
    public async Task AnAcceptedPlanCanBeCalledOffAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        var invitation = await InvitedAsync(bikash.Client, id);
        var waiting = await InvitedAsync(chandra.Client, id);
        var chat = await AcceptedAsync(asha.Client, invitation);
        Assert.Equal(["now_invitation_accepted"], await ToldAsync(people, bikash.Client));
        await SafetyApi.DoneAsync(AnswerAsync(bikash.Client, invitation, "cancel"));
        await SafetyApi.DoneAsync(AnswerAsync(bikash.Client, invitation, "cancel"));

        Assert.Equal((short)NowInvitationStatus.Cancelled, await InvitationStatusAsync(people, invitation));
        Assert.Equal((short)NowStatus.Paused, await SessionStatusAsync(people, id));
        Assert.Equal(["now_plan_cancelled", "now_invitation_received"], await ToldAsync(people, asha.Client));
        Assert.Empty(await ToldAsync(people, bikash.Client));
        Assert.Null((await OwnAsync(asha.Client))!["match"]);

        // The chat stays as agreed, and somebody else can be accepted once the session is shown again.
        await ChatApi.WrittenAsync(bikash.Client, chat, "Sorry, I cannot come.");
        await RefusedAsync(AnswerAsync(asha.Client, waiting, "accept"), HttpStatusCode.Conflict, "now_paused");
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "resume"));
        await AcceptedAsync(asha.Client, waiting);
    }

    [Fact]
    public async Task ACancellationAndANewStartAtTheSameMomentEndThePlanOnceAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        var invitation = await InvitedAsync(bikash.Client, id);
        await AcceptedAsync(asha.Client, invitation);
        var answers = await Task.WhenAll(NowApi.ChangeAsync(asha.Client, id, "resume"),
            AnswerAsync(bikash.Client, invitation, "cancel"));
        Assert.Equal(HttpStatusCode.NoContent, answers[0].StatusCode);
        Assert.Contains(answers[1].StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict });
        Assert.Equal((short)NowStatus.Active, await SessionStatusAsync(people, id));
        var told = (await ToldAsync(people, asha.Client)).Concat(await ToldAsync(people, bikash.Client));
        Assert.Single(told, "now_plan_cancelled");
        Array.ForEach(answers, answer => answer.Dispose());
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
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "resume"));
        await RefusedAsync(AnswerAsync(bikash.Client, invitation, "cancel"), HttpStatusCode.Conflict,
            "invitation_closed");
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        await RefusedAsync(AnswerAsync(bikash.Client, invitation, "cancel"), HttpStatusCode.Conflict, "now_ended");

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(AnswerAsync(bikash.Client, invitation, "cancel"), HttpStatusCode.NotFound, "not_found");
    }
}
