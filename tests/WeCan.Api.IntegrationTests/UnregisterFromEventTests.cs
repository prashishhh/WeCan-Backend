using Xunit;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UnregisterFromEvent: the seat is free at once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UnregisterFromEventTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("capacity", 1));
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await ConflictAsync(RegisterAsync(chandra.Client, id), "event_full");
        await DoneAsync(UnregisterAsync(bikash.Client, id));
        await DoneAsync(UnregisterAsync(bikash.Client, id));
        await DoneAsync(RegisterAsync(chandra.Client, id));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        await NotFoundAsync(UpdatesAsync(bikash.Client, id));
    }

    [Fact]
    public async Task APersonWhoBlockedTheOrganizerCanStillLeaveAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        await DoneAsync(UnregisterAsync(bikash.Client, id));
        await NotFoundAsync(EventsApi.GetAsync(bikash.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => UnregisterAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await NotFoundAsync(UnregisterAsync(bikash.Client, id));
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        await ConflictAsync(UnregisterAsync(bikash.Client, id), "event_closed");
    }
}
