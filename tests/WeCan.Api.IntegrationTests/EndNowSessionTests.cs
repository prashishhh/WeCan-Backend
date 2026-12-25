using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>EndNowSession: invitations expire at once, and the chat stays open for a day (C11).</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class EndNowSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-dolpa-she-phoksundo");
        using var bikash = await NowApi.PersonAsync(people, "np-dolpa-she-phoksundo");
        using var chandra = await NowApi.PersonAsync(people, "np-dolpa-she-phoksundo");
        var id = await StartedAsync(asha.Client, ("minutes", 120));
        var accepted = await InvitedAsync(bikash.Client, id);
        var waiting = await InvitedAsync(chandra.Client, id);
        var chat = await AcceptedAsync(asha.Client, accepted);
        Assert.Equal(["now_invitation_received"], await ToldAsync(people, asha.Client));

        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        Assert.Null(await OwnAsync(asha.Client));
        Assert.Equal((short)NowInvitationStatus.Expired, await InvitationStatusAsync(people, waiting));
        Assert.Empty(await ToldAsync(people, asha.Client));
        Assert.Empty(await ItemsAsync(NowApi.ListAsync(chandra.Client, "?direction=sent")));
        await RefusedAsync(AnswerAsync(asha.Client, waiting, "accept"), HttpStatusCode.Conflict, "now_ended");
        await RefusedAsync(InviteAsync(chandra.Client, id), HttpStatusCode.Conflict, "now_ended");

        // The day is counted from the real end, not from the planned one.
        var clock = people.Api.Registration.Clock;
        clock.Advance(NowRules.ChatStaysOpen - TimeSpan.FromMinutes(1));
        using var inTime = await people.AgainAsync(bikash);
        await ChatApi.WrittenAsync(inTime.Client, chat, "It was nice to meet you.");
        clock.Advance(TimeSpan.FromMinutes(1));
        await ChatApi.AssertReadOnlyAsync(inTime.Client, chat);
        Assert.Single(await ChatApi.TextsAsync(inTime.Client, chat));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => NowApi.ChangeAsync(client, Guid.NewGuid(), "end"),
            ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        await RefusedAsync(NowApi.ChangeAsync(bikash.Client, id, "end"), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(NowApi.ChangeAsync(asha.Client, Guid.NewGuid(), "end"), HttpStatusCode.NotFound,
            "not_found");
        Assert.Equal((short)NowStatus.Active, await SessionStatusAsync(people, id));

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(NowApi.ChangeAsync(asha.Client, id, "end"), HttpStatusCode.NotFound, "not_found");
    }
}
