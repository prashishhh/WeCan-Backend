using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ResumeNowSession: after a pause, and after a match that fell through (C15).</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ResumeNowSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-dolpa-mudkechula");
        using var bikash = await NowApi.PersonAsync(people, "np-dolpa-mudkechula");
        using var chandra = await NowApi.PersonAsync(people, "np-dolpa-mudkechula");
        var id = await StartedAsync(asha.Client);
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "pause"));
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "resume"));
        Assert.Equal([id], await SeenAsync(bikash.Client));

        var first = await InvitedAsync(bikash.Client, id);
        var chat = await AcceptedAsync(asha.Client, first);
        Assert.Empty(await SeenAsync(chandra.Client));
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "resume"));
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "resume"));
        Assert.Equal((short)NowInvitationStatus.Released, await InvitationStatusAsync(people, first));
        Assert.Equal([id], await SeenAsync(chandra.Client));

        // The person whose plan it was is told once, instead of finding nothing in their list (C51).
        Assert.Equal(["now_plan_cancelled"], await ToldAsync(people, bikash.Client));
        Assert.Empty(await ItemsAsync(NowApi.ListAsync(bikash.Client, "?direction=sent")));

        // The first person keeps the chat, cannot invite twice, and somebody else can be accepted now.
        await ChatApi.WrittenAsync(bikash.Client, chat, "Sorry, I could not come.");
        await RefusedAsync(InviteAsync(bikash.Client, id), HttpStatusCode.Conflict, "already_invited");
        await RefusedAsync(AnswerAsync(asha.Client, first, "accept"), HttpStatusCode.Conflict, "invitation_closed");
        Assert.NotEqual(chat, await AcceptedAsync(asha.Client, await InvitedAsync(chandra.Client, id)));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => NowApi.ChangeAsync(client, Guid.NewGuid(), "resume"),
            ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        await RefusedAsync(NowApi.ChangeAsync(bikash.Client, id, "resume"), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(NowApi.ChangeAsync(asha.Client, Guid.NewGuid(), "resume"), HttpStatusCode.NotFound,
            "not_found");
        Assert.Equal((short)NowStatus.Active, await SessionStatusAsync(people, id));

        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        await RefusedAsync(NowApi.ChangeAsync(asha.Client, id, "resume"), HttpStatusCode.Conflict, "now_ended");

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(NowApi.ChangeAsync(asha.Client, id, "resume"), HttpStatusCode.NotFound, "not_found");
    }
}
