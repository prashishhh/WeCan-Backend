using WeCan.Domain.Features.Events;
using Xunit;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CancelEvent: everyone registered is told.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CancelEventTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(RegisterAsync(chandra.Client, id));
        await DoneAsync(UnregisterAsync(chandra.Client, id));
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        Assert.Equal(["event_cancelled"], await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, chandra.Client, id));
        Assert.DoesNotContain("event_cancelled", await ToldAsync(people, asha.Client, id));
        Assert.Equal("cancelled", await CardAsync(asha.Client, id, "status"));
    }

    [Fact]
    public async Task ARunningOneCanBeCancelledAndAFinishedOneNotAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2) + TimeSpan.FromHours(3));
        using var again = await people.AgainAsync(asha);
        await ConflictAsync(ActAsync(again.Client, id, "cancel"), "event_closed");
        var running = await PublishedAsync(people, again.Client);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2) + TimeSpan.FromHours(1));
        using var later = await people.AgainAsync(asha);
        await DoneAsync(ActAsync(later.Client, running, "cancel"));
        Assert.Equal((short)EventState.Cancelled, await StateAsync(running));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "cancel"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await NotFoundAsync(ActAsync(bikash.Client, id, "cancel"));
    }
}
