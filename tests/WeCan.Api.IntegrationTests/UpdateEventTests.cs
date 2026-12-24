using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UpdateEvent: registered people hear about another time or place, and nothing else.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UpdateEventTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("title", "Lake day"), ("capacity", 5))));
        Assert.Equal("Lake day", await CardAsync(bikash.Client, id, "title"));
        Assert.Equal(["event_registered"], await ToldAsync(people, bikash.Client, id));
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("venue", "The old bridge"))));
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("onlineLink", null))));
        Assert.Equal(["event_changed", "event_registered"], await ToldAsync(people, bikash.Client, id));
        Assert.DoesNotContain("event_changed", await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task ALaterStartMovesTheReminderAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var start = people.Api.Registration.Clock.GetUtcNow().AddDays(5);
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("startsAt", start), ("endsAt", start.AddHours(1)))));
        Assert.Equal(start.AddDays(-1), await StaffApi.OwnerScalarAsync<DateTime>(
            "SELECT reminder_at FROM wecan.events WHERE id = $1", id), TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => UpdateAsync(client, Guid.NewGuid(), Plan(people)));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(RegisterAsync(chandra.Client, id));
        await NotFoundAsync(UpdateAsync(bikash.Client, id, Plan(people)));
        await ConflictAsync(UpdateAsync(asha.Client, id, Plan(people, ("capacity", 1))), "capacity_below_registered");
        await RefusedAsync(UpdateAsync(asha.Client, id, Plan(people, ("title", ""))), HttpStatusCode.BadRequest,
            "invalid_input");
        var cancelled = await DraftedAsync(people, asha.Client);
        await DoneAsync(ActAsync(asha.Client, cancelled, "cancel"));
        await ConflictAsync(UpdateAsync(asha.Client, cancelled, Plan(people)), "event_closed");
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        using var again = await people.AgainAsync(asha);
        await ConflictAsync(UpdateAsync(again.Client, id, Plan(people)), "already_started");
    }
}
