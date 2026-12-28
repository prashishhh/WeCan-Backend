using System.Net;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetNowSession: one card, for the people who find it in the list and nobody else.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetNowSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-mugu-soru");
        using var bikash = await NowApi.PersonAsync(people, "np-mugu-soru");
        var id = await StartedAsync(asha.Client, ("category", "music"), ("note", "Guitar in the park"));
        var card = await OpenedAsync(bikash.Client, Sessions, id);
        var listed = Assert.Single(await ItemsAsync(NowApi.BrowseAsync(bikash.Client)))!;
        Assert.Equal(listed["details"]!.ToJsonString(), card["details"]!.ToJsonString());
        Assert.Equal(asha.Id, card["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal("none", card["contact"]!["state"]!.GetValue<string>());
        Assert.False(card["invited"]!.GetValue<bool>());

        // The card says what is between the two, so the app opens no profile for it.
        await InvitedAsync(bikash.Client, id);
        var request = await SentAsync(bikash.Client, asha.Id);
        card = await OpenedAsync(bikash.Client, Sessions, id);
        Assert.True(card["invited"]!.GetValue<bool>());
        Assert.Equal("request_sent", card["contact"]!["state"]!.GetValue<string>());
        Assert.Equal(request, card["contact"]!["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => OpenAsync(client, Guid.NewGuid()), ChatApi.ChatScope);
        using var asha = await NowApi.PersonAsync(people, "np-mugu-soru");
        using var bikash = await NowApi.PersonAsync(people, "np-mugu-soru");
        using var away = await NowApi.PersonAsync(people, "np-mugu-khatyad");
        using var unfinished = await people.HiddenAsync();
        var id = await StartedAsync(asha.Client);
        await RefusedAsync(OpenAsync(unfinished.Client, id), HttpStatusCode.Conflict, "profile_incomplete");
        await RefusedAsync(OpenAsync(away.Client, id), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(OpenAsync(asha.Client, id), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(OpenAsync(bikash.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");

        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "pause"));
        await RefusedAsync(OpenAsync(bikash.Client, id), HttpStatusCode.NotFound, "not_found");
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "resume"));
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, bikash.Id));
        await RefusedAsync(OpenAsync(bikash.Client, id), HttpStatusCode.NotFound, "not_found");
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        var closed = await StartedAsync(asha.Client, ("audience", "connections"));
        using var stranger = await NowApi.PersonAsync(people, "np-mugu-soru");
        await RefusedAsync(OpenAsync(stranger.Client, closed), HttpStatusCode.NotFound, "not_found");

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(OpenAsync(bikash.Client, id), HttpStatusCode.NotFound, "not_found");
    }

    private static Task<HttpResponseMessage> OpenAsync(HttpClient client, Guid id) =>
        GetAsync(client, $"{Sessions}/{id}");
}
