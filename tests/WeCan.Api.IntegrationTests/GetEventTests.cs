using Xunit;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetEvent: everyone reads the venue, and only registered people the link.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetEventTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var before = await OpenedAsync(bikash.Client, id);
        Assert.Null(before["onlineLink"]);
        Assert.Null(before["card"]!["mine"]);
        Assert.True(before["card"]!["isOnline"]!.GetValue<bool>());
        Assert.Equal("The boat house", before["venue"]!.GetValue<string>());
        await SavedItemsApi.AssertShownAsync("event", id, bikash.Client, asha.Client, OpenedAsync);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        var after = await OpenedAsync(bikash.Client, id);
        Assert.Equal(Link, after["onlineLink"]!.GetValue<string>());
        Assert.Equal("registered", after["card"]!["mine"]!.GetValue<string>());
        await DoneAsync(UnregisterAsync(bikash.Client, id));
        Assert.Null((await OpenedAsync(bikash.Client, id))["onlineLink"]);
    }

    [Fact]
    public async Task RegisteredPeopleKeepItAndOthersLoseItAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        await DoneAsync(BlockAsync(asha.Client, chandra.Id));
        Assert.Equal(Link, (await OpenedAsync(bikash.Client, id))["onlineLink"]!.GetValue<string>());
        await NotFoundAsync(EventsApi.GetAsync(chandra.Client, id));
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        Assert.Equal("cancelled", await CardAsync(bikash.Client, id, "status"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => EventsApi.GetAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await NotFoundAsync(EventsApi.GetAsync(bikash.Client, Guid.NewGuid()));
        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        await NotFoundAsync(EventsApi.GetAsync(bikash.Client, id));
    }
}
