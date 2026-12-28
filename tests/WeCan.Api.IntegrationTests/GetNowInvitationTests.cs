using System.Net;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetNowInvitation: one invitation, for its two people while a list of theirs holds it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetNowInvitationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await ConnectAsync(asha, bikash);
        var id = await StartedAsync(asha.Client, ("category", "music"), ("note", "Guitar in the park"));
        var invitation = await InvitedAsync(bikash.Client, id, "I bring tea.");

        var received = await OpenedAsync(asha.Client, Invitations, invitation);
        Assert.Equal("received", received["direction"]!.GetValue<string>());
        Assert.Equal(bikash.Id, received["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal("I bring tea.", received["note"]!.GetValue<string>());

        // The sender sees what the meeting is about, and that the two are connected.
        var chat = await AcceptedAsync(asha.Client, invitation);
        var sent = await OpenedAsync(bikash.Client, Invitations, invitation);
        Assert.Equal("sent", sent["direction"]!.GetValue<string>());
        Assert.Equal(asha.Id, sent["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal("Guitar in the park", sent["details"]!["note"]!.GetValue<string>());
        Assert.Equal("music", sent["details"]!["category"]!["code"]!.GetValue<string>());
        Assert.Equal("connected", sent["contact"]!["state"]!.GetValue<string>());
        Assert.Equal(chat, sent["conversationId"]!.GetValue<Guid>());
        var listed = Assert.Single(await ItemsAsync(NowApi.ListAsync(bikash.Client, "?direction=sent")))!;
        Assert.Equal(listed["details"]!.ToJsonString(), sent["details"]!.ToJsonString());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => OpenAsync(client, Guid.NewGuid()), ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        var declined = await InvitedAsync(bikash.Client, id);
        var waiting = await InvitedAsync(chandra.Client, id);
        await RefusedAsync(OpenAsync(chandra.Client, declined), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(OpenAsync(asha.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
        await SafetyApi.DoneAsync(AnswerAsync(asha.Client, declined, "decline"));
        await RefusedAsync(OpenAsync(bikash.Client, declined), HttpStatusCode.NotFound, "not_found");
        await OpenedAsync(chandra.Client, Invitations, waiting);
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, chandra.Id));
        await RefusedAsync(OpenAsync(chandra.Client, waiting), HttpStatusCode.NotFound, "not_found");

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(OpenAsync(asha.Client, waiting), HttpStatusCode.NotFound, "not_found");
    }

    private static Task<HttpResponseMessage> OpenAsync(HttpClient client, Guid id) =>
        GetAsync(client, $"{Invitations}/{id}");
}
