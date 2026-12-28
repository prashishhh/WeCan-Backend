using System.Net;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetOwnNow: the running session with its match, and the last choices afterwards.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetOwnNowTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using (var before = await GetAsync(asha.Client, Own))
        {
            var empty = await AccountNamesApi.OkAsync(before);
            Assert.Null(empty["session"]);
            Assert.Null(empty["lastChoices"]);
            Assert.Equal(20, empty["invitationsLeft"]!.GetValue<int>());
        }

        var id = await StartedAsync(asha.Client, ("category", "music"), ("note", "Guitar in the park"));
        var invitation = await InvitedAsync(bikash.Client, id);
        var waiting = await InvitedAsync(chandra.Client, id);
        var active = (await OwnAsync(asha.Client))!;
        Assert.Equal(id, active["sessionId"]!.GetValue<Guid>());
        Assert.Equal("active", active["status"]!.GetValue<string>());
        Assert.Equal(2, active["waitingInvitations"]!.GetValue<int>());
        Assert.Null(active["match"]);

        // An invitation counts for 24 hours, also after it was taken back.
        await SafetyApi.DoneAsync(AnswerAsync(chandra.Client, waiting, "cancel"));
        using (var sender = await GetAsync(chandra.Client, Own))
        {
            Assert.Equal(19, (await AccountNamesApi.OkAsync(sender))["invitationsLeft"]!.GetValue<int>());
        }

        var chat = await AcceptedAsync(asha.Client, invitation);
        var matched = (await OwnAsync(asha.Client))!;
        Assert.Equal("matched", matched["status"]!.GetValue<string>());
        Assert.Equal(0, matched["waitingInvitations"]!.GetValue<int>());
        Assert.Equal(chat, matched["match"]!["conversationId"]!.GetValue<Guid>());
        Assert.Equal(bikash.Id, matched["match"]!["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal("none", matched["match"]!["contact"]!["state"]!.GetValue<string>());

        // The time is over although no job has run, and the choices fill in the next form.
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(60));
        using var later = await people.AgainAsync(asha);
        using var response = await GetAsync(later.Client, Own);
        var after = await AccountNamesApi.OkAsync(response);
        Assert.Null(after["session"]);
        Assert.Equal("Guitar in the park", after["lastChoices"]!["note"]!.GetValue<string>());
        Assert.Equal("music", after["lastChoices"]!["category"]!["code"]!.GetValue<string>());
        Assert.Equal(60, after["lastChoices"]!["minutes"]!.GetValue<int>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => GetAsync(client, Own), ChatApi.ChatScope);
        using var asha = await people.HiddenAsync();
        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(GetAsync(asha.Client, Own), HttpStatusCode.NotFound, "not_found");
    }
}
