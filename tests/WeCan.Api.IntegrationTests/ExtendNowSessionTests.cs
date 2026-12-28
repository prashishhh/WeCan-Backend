using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ExtendNowSession: more time up to two hours, for the session, its invitations and its chat (C51).</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ExtendNowSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var clock = people.Api.Registration.Clock;
        var id = await StartedAsync(asha.Client, ("minutes", 30));
        var start = (await OwnAsync(asha.Client))!["details"]!["startsAt"]!.GetValue<DateTimeOffset>();
        var chat = await AcceptedAsync(asha.Client, await InvitedAsync(bikash.Client, id));

        // The notice about the first end is taken back, and there is a new one before the new end.
        clock.Advance(TimeSpan.FromMinutes(25));
        await KeepTimeAsync(people);
        using var soon = await people.AgainAsync(asha);
        Assert.Contains("now_ending", await ToldAsync(people, soon.Client));
        Assert.Equal(start.AddMinutes(90), await ExtendedAsync(soon.Client, id, 90));
        Assert.Equal(start.AddMinutes(90), await ExtendedAsync(soon.Client, id, 90));
        await KeepTimeAsync(people);
        Assert.DoesNotContain("now_ending", await ToldAsync(people, soon.Client));
        var own = (await OwnAsync(soon.Client))!;
        Assert.Equal("matched", own["status"]!.GetValue<string>());
        Assert.Equal(90, own["details"]!["minutes"]!.GetValue<int>());

        clock.Advance(TimeSpan.FromMinutes(56));
        await KeepTimeAsync(people);
        using var later = await people.AgainAsync(asha);
        Assert.Single(await ToldAsync(people, later.Client), "now_ending");
        Assert.Equal((short)NowStatus.Matched, await SessionStatusAsync(people, id));

        // The chat follows the new end: 24 hours after it, and not after the old one (C11).
        clock.Advance(start.AddMinutes(90).AddHours(24).AddMinutes(-1) - clock.GetUtcNow());
        using var last = await people.AgainAsync(bikash);
        await ChatApi.WrittenAsync(last.Client, chat, "Thank you for today.");
        clock.Advance(TimeSpan.FromMinutes(1));
        using var closed = await ChatApi.WriteAsync(last.Client, chat, "Too late");
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
    }

    [Fact]
    public async Task APausedSessionAndItsInvitationsGetMoreTimeAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client, ("minutes", 30));
        var waiting = await InvitedAsync(bikash.Client, id);
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "pause"));
        var endsAt = await ExtendedAsync(asha.Client, id, 120);
        Assert.Equal((short)NowStatus.Paused, await SessionStatusAsync(people, id));
        var sent = await OpenedAsync(bikash.Client, Invitations, waiting);
        Assert.Equal("pending", sent["status"]!.GetValue<string>());
        Assert.Equal(endsAt, sent["sessionEndsAt"]!.GetValue<DateTimeOffset>());
    }

    // A block closes the chat for good. More time for the session does not open it again.
    [Fact]
    public async Task AChatThatWasClosedByABlockStaysClosedAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client, ("minutes", 30));
        var chat = await AcceptedAsync(asha.Client, await InvitedAsync(bikash.Client, id));
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, bikash.Id));
        await SafetyApi.DoneAsync(SafetyApi.UnblockAsync(asha.Client, bikash.Id));
        await ExtendedAsync(asha.Client, id, 60);
        using var refused = await ChatApi.WriteAsync(bikash.Client, chat, "Still there?");
        Assert.False(refused.IsSuccessStatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => NowApi.ExtendAsync(client, Guid.NewGuid(), 60),
            ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client, ("minutes", 90));
        foreach (var minutes in new[] { 0, -30, 91, 150 })
        {
            await RefusedAsync(NowApi.ExtendAsync(asha.Client, id, minutes), HttpStatusCode.BadRequest,
                "invalid_input");
        }

        await RefusedAsync(NowApi.ExtendAsync(asha.Client, id, 60), HttpStatusCode.Conflict, "now_not_longer");
        await RefusedAsync(NowApi.ExtendAsync(bikash.Client, id, 120), HttpStatusCode.NotFound, "not_found");
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        await RefusedAsync(NowApi.ExtendAsync(asha.Client, id, 120), HttpStatusCode.Conflict, "now_ended");

        // Nothing happens after the end time, also while the job that closes the session is late.
        var late = await StartedAsync(asha.Client, ("minutes", 30));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(30));
        using var after = await people.AgainAsync(asha);
        await RefusedAsync(NowApi.ExtendAsync(after.Client, late, 60), HttpStatusCode.Conflict, "now_ended");

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(NowApi.ExtendAsync(after.Client, late, 60), HttpStatusCode.NotFound, "not_found");
    }

    private static async Task<DateTimeOffset> ExtendedAsync(HttpClient client, Guid id, int minutes)
    {
        using var response = await NowApi.ExtendAsync(client, id, minutes);
        return (await AccountNamesApi.OkAsync(response))["endsAt"]!.GetValue<DateTimeOffset>();
    }
}
