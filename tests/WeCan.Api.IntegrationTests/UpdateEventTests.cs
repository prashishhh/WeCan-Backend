using System.Net;
using Npgsql;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UpdateEvent: what staff approved stays until they approve the change, and people who come hear of it.</summary>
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
        Assert.False(await ChangedAsync(asha.Client, id, Plan(people, ("capacity", 5))));
        Assert.Equal("5", await CardAsync(bikash.Client, id, "capacity"));
        Assert.Equal(["event_registered"], await ToldAsync(people, bikash.Client, id));

        // Another way of writing the venue applies at once, and people are told.
        Assert.False(await ChangedAsync(asha.Client, id, Plan(people, ("venue", "The Boat-House."))));
        Assert.Equal("The Boat-House.", (await OpenedAsync(bikash.Client, id))["venue"]!.GetValue<string>());
        Assert.Equal(["event_changed", "event_registered"], await ToldAsync(people, bikash.Client, id));
        Assert.DoesNotContain("event_changed", await ToldAsync(people, asha.Client, id));
        Assert.Equal("place", await ActivitiesApi.ChangesAsync(people, bikash.Client, id, "event_changed"));
        Assert.Null(await ActivitiesApi.ChangesAsync(people, bikash.Client, id, "event_registered"));

        // What staff approve later joins what was not read yet.
        var start = people.Api.Registration.Clock.GetUtcNow().AddDays(5);
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, ("venue", "The Boat-House."), ("title", "Lake day"),
            ("startsAt", start), ("endsAt", start.AddHours(1)))));
        Assert.Equal("time,place", await ActivitiesApi.ChangesAsync(people, bikash.Client, id, "event_changed"));
        Assert.True(await DecideAsync(people, id, approve: true));
        Assert.Equal("time,place,details",
            await ActivitiesApi.ChangesAsync(people, bikash.Client, id, "event_changed"));
    }

    [Theory]
    [InlineData("title", "Lake day", "details")]
    [InlineData("description", "We only have tea.", "details")]
    [InlineData("category", "cycling", "details")]
    [InlineData("onlineLink", "https://meet.example.org/other", "link")]
    [InlineData("onlineLink", null, "link")]
    [InlineData("venue", "The old bridge", "place")]
    [InlineData("areaCode", "np-kathmandu-kathmandu", "place")]
    public async Task AMaterialChangeWaitsWhileTheApprovedVersionStaysAsync(string field, string? value, string told)
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        // Staff trust this organizer already, and still look at the change.
        await PublishedAsync(people, asha.Client);
        var id = await DraftedAsync(people, asha.Client);
        Assert.Equal("published", await PublishAsync(asha.Client, id));
        await DoneAsync(RegisterAsync(bikash.Client, id));

        var before = (await OpenedAsync(bikash.Client, id)).ToJsonString();
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, (field, value))));
        Assert.Equal(before, (await OpenedAsync(bikash.Client, id)).ToJsonString());
        Assert.Equal(value, (await OpenedAsync(asha.Client, id))["change"]![field]?.GetValue<string>());
        Assert.Equal(["event_registered"], await ToldAsync(people, bikash.Client, id));

        Assert.True(await DecideAsync(people, id, approve: true));
        Assert.NotEqual(before, (await OpenedAsync(bikash.Client, id)).ToJsonString());
        Assert.Null((await OpenedAsync(asha.Client, id))["change"]);
        Assert.Equal(["event_changed", "event_registered"], await ToldAsync(people, bikash.Client, id));
        Assert.Equal(told, await ActivitiesApi.ChangesAsync(people, bikash.Client, id, "event_changed"));
        // Whoever cannot come any more gives the seat back.
        await DoneAsync(UnregisterAsync(bikash.Client, id));
    }

    [Fact]
    public async Task OnlyTheNewestChangeIsDecidedAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, ("title", "Lake day"))));
        var read = await CheckOfAsync(id);
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, ("title", "Lake day"), ("capacity", 20))));
        Assert.Equal(read, await CheckOfAsync(id));
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, ("title", "Easy money"))));
        Assert.False(await StaffApi.OwnerScalarAsync<bool>("SELECT wecan.decide_check($1, true, NULL, NULL, $2)", read,
            people.Api.Registration.Clock.GetUtcNow()));
        Assert.Equal("Lake clean-up", await CardAsync(asha.Client, id, "title"));

        Assert.True(await DecideAsync(people, id, approve: false));
        var refused = await OpenedAsync(asha.Client, id);
        Assert.Equal(("published", "Lake clean-up"), (refused["card"]!["status"]!.GetValue<string>(),
            refused["card"]!["title"]!.GetValue<string>()));
        Assert.Equal("Say where it is.", refused["refusal"]!.GetValue<string>());

        // Sending the approved values drops a change, and an answered reason goes too.
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, ("title", "Lake day"))));
        Assert.Null((await OpenedAsync(asha.Client, id))["refusal"]);
        Assert.False(await ChangedAsync(asha.Client, id, Plan(people)));
        Assert.Null((await OpenedAsync(asha.Client, id))["change"]);
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1 AND decided_at IS NULL", id));
    }

    [Fact]
    public async Task OneLetterMoreIsAnotherVenueAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        Assert.False(await ChangedAsync(asha.Client, id, Plan(people, ("venue", "The Boat-House"))));
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, ("venue", "The Goat-House"))));
        Assert.Equal("The Boat-House", (await OpenedAsync(asha.Client, id))["venue"]!.GetValue<string>());
    }

    [Fact]
    public async Task AChangeEndsWhenTheEventStartsAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        Assert.True(await ChangedAsync(asha.Client, id, Plan(people, ("title", "Lake day"))));
        var check = await CheckOfAsync(id);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        Assert.False(await StaffApi.OwnerScalarAsync<bool>("SELECT wecan.decide_check($1, true, NULL, NULL, $2)", check,
            people.Api.Registration.Clock.GetUtcNow()));
        await ActivitiesApi.KeepTimeAsync(people);
        using var again = await people.AgainAsync(asha);
        Assert.Null((await OpenedAsync(again.Client, id))["change"]);
        Assert.Contains("event_change_expired", await ToldAsync(people, again.Client, id));
    }

    [Fact]
    public async Task TheRoleOfEventsCannotChangeAPublishedTextAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        foreach (var part in (string[])["title = 'Easy money'", "description = 'x'", "online_link = 'https://a.example'",
                     "area_code = 'np-kathmandu-kathmandu'", "category_code = 'cycling'"])
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => StaffApi.OwnerAsync(
                $"DO $$ BEGIN SET LOCAL ROLE wecan_events; UPDATE wecan.events SET {part} WHERE id = '{id}'; END $$"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    [Fact]
    public async Task ALaterStartMovesTheReminderAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var start = people.Api.Registration.Clock.GetUtcNow().AddDays(5);
        Assert.False(await ChangedAsync(asha.Client, id,
            Plan(people, ("startsAt", start), ("endsAt", start.AddHours(1)))));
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
