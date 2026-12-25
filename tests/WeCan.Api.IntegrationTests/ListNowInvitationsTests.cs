using System.Net;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListNowInvitations: waiting and accepted ones of sessions that still run, in both directions.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListNowInvitationsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        var first = await InvitedAsync(bikash.Client, id, "Tea?");
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await InvitedAsync(chandra.Client, id);
        var chat = await AcceptedAsync(asha.Client, first);

        var received = await ItemsAsync(NowApi.ListAsync(asha.Client));
        Assert.Equal([second, first], received.Select(item => item!["invitationId"]!.GetValue<Guid>()));
        Assert.Equal(["pending", "accepted"], received.Select(item => item!["status"]!.GetValue<string>()));
        Assert.Null(received[0]!["conversationId"]);
        var sent = Assert.Single(await ItemsAsync(NowApi.ListAsync(bikash.Client, "?direction=sent")))!;
        Assert.Equal(asha.Id, sent["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(chat, sent["conversationId"]!.GetValue<Guid>());
        Assert.Equal(id, sent["sessionId"]!.GetValue<Guid>());
        Assert.Equal("Tea?", sent["note"]!.GetValue<string>());
        Assert.Empty(await ItemsAsync(NowApi.ListAsync(bikash.Client)));

        using var response = await NowApi.ListAsync(asha.Client, "?direction=received&limit=1");
        var page = await AccountNamesApi.OkAsync(response);
        var rest = await ItemsAsync(
            NowApi.ListAsync(asha.Client, "?direction=received&limit=1&cursor=" + page["nextCursor"]));
        Assert.Equal(first, Assert.Single(rest)!["invitationId"]!.GetValue<Guid>());

        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(60));
        using var later = await people.AgainAsync(asha);
        Assert.Empty(await ItemsAsync(NowApi.ListAsync(later.Client)));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => NowApi.ListAsync(client), ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        foreach (var query in new[] { "", "?direction=both", "?direction=sent&limit=0", "?direction=sent&cursor=made-up" })
        {
            await RefusedAsync(NowApi.ListAsync(asha.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(NowApi.ListAsync(asha.Client), HttpStatusCode.NotFound, "not_found");
    }
}
