using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetActivity: each person sees what is meant for them.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var before = await OpenedAsync(bikash.Client, id);
        Assert.True(before["hasMeetingPlace"]!.GetValue<bool>());
        Assert.Null(before["meetingPlace"]);
        Assert.Null(before["conversationId"]);
        Assert.Null(before["card"]!["mine"]);

        await SavedItemsApi.AssertShownAsync("activity", id, bikash.Client, asha.Client, OpenedAsync);

        Assert.Equal("accepted", await JoinedAsync(bikash.Client, id));
        var after = await OpenedAsync(bikash.Client, id);
        Assert.Equal("The north gate", after["meetingPlace"]!.GetValue<string>());
        Assert.NotNull(after["conversationId"]);
        Assert.Equal("accepted", after["card"]!["mine"]!.GetValue<string>());
        Assert.Equal(2, after["card"]!["going"]!.GetValue<int>());

        // The host may show the place to everyone.
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("placeShownTo", "everyone"))));
        Assert.Equal("The north gate",
            (await OpenedAsync(chandra.Client, id))["meetingPlace"]!.GetValue<string>());
    }

    [Fact]
    public async Task AHiddenHostIsNamedWithoutAWayToTheirProfileAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        using var gone = await DiscoveryProfileApi.VisibilityAsync(asha.Client, visible: false);
        Assert.Equal(HttpStatusCode.OK, gone.StatusCode);
        var host = (await OpenedAsync(bikash.Client, id))["card"]!["host"]!;
        Assert.NotNull(host["displayName"]);
        Assert.Null(host["username"]);
        Assert.Null(host["photo"]);
    }

    [Fact]
    public async Task AfterTheEndOnlyTheGroupOpensItAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        Assert.Equal("cancelled", (await OpenedAsync(bikash.Client, id))["card"]!["status"]!.GetValue<string>());
        Assert.Equal("cancelled", (await OpenedAsync(asha.Client, id))["card"]!["status"]!.GetValue<string>());
        await NotFoundAsync(ActivitiesApi.GetAsync(chandra.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => ActivitiesApi.GetAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var closed = await PublishedAsync(people, asha.Client, ("visibility", "invite_only"));
        await NotFoundAsync(ActivitiesApi.GetAsync(bikash.Client, closed));
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await DoneAsync(BlockAsync(chandra.Client, asha.Id));
        await NotFoundAsync(ActivitiesApi.GetAsync(bikash.Client, id));
        await NotFoundAsync(ActivitiesApi.GetAsync(chandra.Client, id));
    }
}
