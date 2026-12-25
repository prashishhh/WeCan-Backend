using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SendNowInvitation: once for each session, only by people it is meant for, within a daily limit.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SendNowInvitationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-dolpa-thuli-bheri");
        using var bikash = await NowApi.PersonAsync(people, "np-dolpa-thuli-bheri");
        var id = await StartedAsync(asha.Client);
        var invitation = await InvitedAsync(bikash.Client, id, " I know a good place. ");
        Assert.Equal((short)NowInvitationStatus.Pending, await InvitationStatusAsync(people, invitation));
        Assert.Equal(["now_invitation_received"], await ToldAsync(people, asha.Client));
        var received = Assert.Single(await ItemsAsync(NowApi.ListAsync(asha.Client)))!;
        Assert.Equal("I know a good place.", received["note"]!.GetValue<string>());
        Assert.True(Assert.Single(await ItemsAsync(NowApi.BrowseAsync(bikash.Client)))!["invited"]!.GetValue<bool>());

        // Several taps send one invitation.
        using var chandra = await NowApi.PersonAsync(people, "np-dolpa-thuli-bheri");
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => InviteAsync(chandra.Client, id)));
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
        foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(refused, HttpStatusCode.Conflict, "already_invited");
        }

        Array.ForEach(answers, answer => answer.Dispose());
    }

    [Fact]
    public async Task ABlockClosesEverythingBetweenTheTwoAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-dolpa-tripurasundari");
        using var bikash = await NowApi.PersonAsync(people, "np-dolpa-tripurasundari");
        using var chandra = await NowApi.PersonAsync(people, "np-dolpa-tripurasundari");
        var id = await StartedAsync(asha.Client);
        var waiting = await InvitedAsync(chandra.Client, id);
        var invitation = await InvitedAsync(bikash.Client, id);
        var chat = await AcceptedAsync(asha.Client, invitation);
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, bikash.Id));

        Assert.Equal((short)NowInvitationStatus.Cancelled, await InvitationStatusAsync(people, invitation));
        await ChatApi.AssertReadOnlyAsync(bikash.Client, chat);
        Assert.Empty(await SeenAsync(bikash.Client));
        Assert.Empty(await ToldAsync(people, bikash.Client));
        await RefusedAsync(InviteAsync(bikash.Client, id), HttpStatusCode.NotFound, "not_found");

        // The session waits for its publisher, and the invitation of somebody else is not touched.
        var own = (await OwnAsync(asha.Client))!;
        Assert.Equal("paused", own["status"]!.GetValue<string>());
        Assert.Null(own["match"]);
        Assert.Equal((short)NowInvitationStatus.Pending, await InvitationStatusAsync(people, waiting));
    }

    [Fact]
    public async Task ABlockAlwaysWinsAgainstAnInvitationAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        for (var round = 0; round < 5; round++)
        {
            using var bikash = await people.VisibleAsync();
            var answers = await Task.WhenAll(InviteAsync(bikash.Client, id),
                SafetyApi.BlockAsync(asha.Client, bikash.Id));
            Assert.Equal(HttpStatusCode.NoContent, answers[1].StatusCode);
            Assert.True(answers[0].StatusCode is HttpStatusCode.Created or HttpStatusCode.NotFound);
            Assert.Equal(0, await people.Api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.now_invitations WHERE inviter_id = $1 AND status = 1", bikash.Id));
            Array.ForEach(answers, answer => answer.Dispose());
        }
    }

    [Fact]
    public async Task TheDailyLimitEndsWithItsOldestInvitationAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        for (var i = 0; i < NowRules.InvitationsPerWindow; i++)
        {
            var id = await StartedAsync(asha.Client);
            await InvitedAsync(bikash.Client, id);
            await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        }

        var next = await StartedAsync(asha.Client);
        using var refused = await InviteAsync(bikash.Client, next);
        await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(NowRules.Window, refused.Headers.RetryAfter!.Delta);

        people.Api.Registration.Clock.Advance(NowRules.Window);
        using var host = await people.AgainAsync(asha);
        using var visitor = await people.AgainAsync(bikash);
        await InvitedAsync(visitor.Client, await StartedAsync(host.Client));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => InviteAsync(client, Guid.NewGuid()), ChatApi.ChatScope);

        using var asha = await NowApi.PersonAsync(people, "np-dolpa-dolpo-buddha");
        using var bikash = await NowApi.PersonAsync(people, "np-dolpa-dolpo-buddha");
        using var away = await NowApi.PersonAsync(people, "np-humla-kharpunath");
        var id = await StartedAsync(asha.Client, ("audience", "connections"));

        // A stranger learns nothing about a session for connections, also with its identifier. The same goes for a
        // person who is elsewhere, and for the publisher.
        await RefusedAsync(InviteAsync(bikash.Client, id), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(InviteAsync(bikash.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        await RefusedAsync(InviteAsync(bikash.Client, id), HttpStatusCode.NotFound, "not_found");
        id = await StartedAsync(asha.Client);
        await RefusedAsync(InviteAsync(away.Client, id), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(InviteAsync(asha.Client, id), HttpStatusCode.NotFound, "not_found");

        await RefusedAsync(InviteAsync(bikash.Client, id, new string('a', NowNote.MaxLength + 1)),
            HttpStatusCode.BadRequest, "invalid_note");
        await RefusedAsync(InviteAsync(bikash.Client, id, "muji"), HttpStatusCode.BadRequest, "text_not_allowed");

        // Taking part needs a finished setup with an approved photo, and a visible profile (C5, C13).
        using var chandra = await people.HiddenAsync();
        await PeopleApi.ChangeAsync(chandra, ("areaCode", "np-dolpa-dolpo-buddha"));
        Assert.Equal([id], await SeenAsync(chandra.Client));
        using var unfinished = await InviteAsync(chandra.Client, id);
        Assert.Equal(["photo"],
            Strings((await AssertProblemAsync(unfinished, HttpStatusCode.Conflict, "profile_incomplete"))["missing"]));
        await PhotosApi.ApprovedAsync(chandra.Id);
        await RefusedAsync(InviteAsync(chandra.Client, id), HttpStatusCode.Conflict, "profile_hidden");

        // It ended a second ago, and no job has run.
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(60));
        using var late = await people.AgainAsync(bikash);
        await RefusedAsync(InviteAsync(late.Client, id), HttpStatusCode.Conflict, "now_ended");
        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(InviteAsync(late.Client, id), HttpStatusCode.NotFound, "not_found");
    }
}
