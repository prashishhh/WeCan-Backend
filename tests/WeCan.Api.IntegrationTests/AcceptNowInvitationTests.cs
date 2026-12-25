using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AcceptNowInvitation: one at a time, in time, and with a chat that ends a day after the session.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AcceptNowInvitationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client, ("minutes", 30));
        var invitation = await InvitedAsync(bikash.Client, id);
        var chat = await AcceptedAsync(asha.Client, invitation);
        Assert.Equal(chat, await AcceptedAsync(asha.Client, invitation));
        Assert.Equal((short)NowStatus.Matched, await SessionStatusAsync(people, id));
        Assert.Equal(["now_invitation_accepted"], await ToldAsync(people, bikash.Client));
        Assert.Empty(await ToldAsync(people, asha.Client));

        // It opens a chat and connects nobody.
        await ChatApi.WrittenAsync(bikash.Client, chat, "On my way");
        Assert.Empty(await ItemsAsync(ConnectionsApi.ListAsync(bikash.Client)));

        var clock = people.Api.Registration.Clock;
        clock.Advance(TimeSpan.FromMinutes(30) + NowRules.ChatStaysOpen - TimeSpan.FromSeconds(1));
        using var inTime = await people.AgainAsync(bikash);
        await ChatApi.WrittenAsync(inTime.Client, chat, "Thank you!");
        clock.Advance(TimeSpan.FromSeconds(1));
        await ChatApi.AssertReadOnlyAsync(inTime.Client, chat);
        Assert.Equal(2, (await ChatApi.TextsAsync(inTime.Client, chat)).Count);
    }

    [Fact]
    public async Task ConnectingKeepsTheChatOpenAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var invitation = await InvitedAsync(bikash.Client, await StartedAsync(asha.Client));
        var chat = await AcceptedAsync(asha.Client, invitation);
        Assert.Equal(chat, await ChatApi.OpenAsync(bikash, asha));

        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(3));
        using var later = await people.AgainAsync(asha);
        await ChatApi.WrittenAsync(later.Client, chat, "Coffee again?");
    }

    [Fact]
    public async Task OfTwoAtTheSameMomentOneIsAcceptedAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        for (var round = 0; round < 5; round++)
        {
            var id = await StartedAsync(asha.Client);
            Guid[] invitations = [await InvitedAsync(bikash.Client, id), await InvitedAsync(chandra.Client, id)];
            var answers = await Task.WhenAll(invitations.Select(one => AnswerAsync(asha.Client, one, "accept")));
            Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
            await AssertProblemAsync(answers.Single(answer => answer.StatusCode != HttpStatusCode.OK),
                HttpStatusCode.Conflict, "now_matched");
            Array.ForEach(answers, answer => answer.Dispose());
            await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => AnswerAsync(client, Guid.NewGuid(), "accept"),
            ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client, ("minutes", 30));
        var invitation = await InvitedAsync(bikash.Client, id);
        foreach (var client in new[] { bikash.Client, chandra.Client })
        {
            await RefusedAsync(AnswerAsync(client, invitation, "accept"), HttpStatusCode.NotFound, "not_found");
        }

        // Somebody who is suspended takes their invitation with them.
        var gone = await InvitedAsync(chandra.Client, id);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", chandra.Id);
        await RefusedAsync(AnswerAsync(asha.Client, gone, "accept"), HttpStatusCode.Conflict, "invitation_closed");
        Assert.Single(await ToldAsync(people, asha.Client));

        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(30));
        using var late = await people.AgainAsync(asha);
        await RefusedAsync(AnswerAsync(late.Client, invitation, "accept"), HttpStatusCode.Conflict, "now_ended");
        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(AnswerAsync(late.Client, invitation, "accept"), HttpStatusCode.NotFound, "not_found");
    }
}
