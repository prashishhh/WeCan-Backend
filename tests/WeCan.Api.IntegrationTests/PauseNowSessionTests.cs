using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>PauseNowSession: hides the session, and waiting invitations cannot be accepted meanwhile.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PauseNowSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-dolpa-jagadulla");
        using var bikash = await NowApi.PersonAsync(people, "np-dolpa-jagadulla");
        using var chandra = await NowApi.PersonAsync(people, "np-dolpa-jagadulla");
        var id = await StartedAsync(asha.Client);
        var endsAt = (await OwnAsync(asha.Client))!["details"]!["endsAt"]!.GetValue<DateTimeOffset>();
        var invitation = await InvitedAsync(bikash.Client, id);
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "pause"));
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "pause"));

        Assert.Empty(await SeenAsync(chandra.Client));
        await RefusedAsync(InviteAsync(chandra.Client, id), HttpStatusCode.Conflict, "now_unavailable");
        await RefusedAsync(AnswerAsync(asha.Client, invitation, "accept"), HttpStatusCode.Conflict, "now_paused");
        Assert.Single(await ItemsAsync(NowApi.ListAsync(asha.Client)));
        var paused = (await OwnAsync(asha.Client))!;
        Assert.Equal("paused", paused["status"]!.GetValue<string>());
        Assert.Equal(endsAt, paused["details"]!["endsAt"]!.GetValue<DateTimeOffset>());
    }

    [Fact]
    public async Task APauseAndAnAcceptanceNeverBothWinAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        for (var round = 0; round < 5; round++)
        {
            var id = await StartedAsync(asha.Client);
            var invitation = await InvitedAsync(bikash.Client, id);
            var answers = await Task.WhenAll(NowApi.ChangeAsync(asha.Client, id, "pause"),
                AnswerAsync(asha.Client, invitation, "accept"));
            var paused = answers[0].StatusCode == HttpStatusCode.NoContent;
            Assert.Equal(paused ? HttpStatusCode.Conflict : HttpStatusCode.OK, answers[1].StatusCode);
            Assert.Equal((short)(paused ? NowStatus.Paused : NowStatus.Matched),
                await SessionStatusAsync(people, id));
            await AssertProblemAsync(answers[paused ? 1 : 0], HttpStatusCode.Conflict,
                paused ? "now_paused" : "now_matched");
            Array.ForEach(answers, answer => answer.Dispose());
            await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => NowApi.ChangeAsync(client, Guid.NewGuid(), "pause"),
            ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        await RefusedAsync(NowApi.ChangeAsync(bikash.Client, id, "pause"), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(NowApi.ChangeAsync(asha.Client, Guid.NewGuid(), "pause"), HttpStatusCode.NotFound,
            "not_found");
        Assert.Equal((short)NowStatus.Active, await SessionStatusAsync(people, id));

        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(60));
        using var later = await people.AgainAsync(asha);
        await RefusedAsync(NowApi.ChangeAsync(later.Client, id, "pause"), HttpStatusCode.Conflict, "now_ended");

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(NowApi.ChangeAsync(later.Client, id, "pause"), HttpStatusCode.NotFound, "not_found");
    }
}
