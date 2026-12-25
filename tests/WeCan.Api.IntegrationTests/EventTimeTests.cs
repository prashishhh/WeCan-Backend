using System.Text.Json.Nodes;
using WeCan.Domain.Features.Events;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>What happens to events without anybody's action.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class EventTimeTests
{
    [Fact]
    public async Task EveryoneIsRemindedOnceAndTheEventCompletesAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        var clock = people.Api.Registration.Clock;
        clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        await ActivitiesApi.KeepTimeAsync(people);
        using var before = await people.AgainAsync(bikash);
        Assert.Equal(["event_registered"], await ToldAsync(people, before.Client, id));
        clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(ActivitiesApi.KeepTimeAsync(people), ActivitiesApi.KeepTimeAsync(people));
        Assert.Equal(["event_reminder", "event_registered"], await ToldAsync(people, before.Client, id));
        using var organizer = await people.AgainAsync(asha);
        Assert.Contains("event_reminder", await ToldAsync(people, organizer.Client, id));

        clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromHours(3));
        await ActivitiesApi.KeepTimeAsync(people);
        using var after = await people.AgainAsync(bikash);
        Assert.Equal("completed", await CardAsync(after.Client, id, "status"));
        await ConflictAsync(UnregisterAsync(after.Client, id), "event_closed");
    }

    [Fact]
    public async Task LeftoversAreRemovedAfterThirtyDaysAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var draft = await DraftedAsync(people, asha.Client);
        var kept = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, kept));
        await DoneAsync(RegisterAsync(chandra.Client, kept));
        await DoneAsync(UnregisterAsync(chandra.Client, kept));
        await DoneAsync(ActAsync(asha.Client, draft, "cancel"));
        await DoneAsync(ActAsync(asha.Client, kept, "cancel"));
        var clock = people.Api.Registration.Clock;
        clock.Advance(EventRules.LeftoversKeptFor - TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "events");
        Assert.Equal((short)EventState.Cancelled, await StateAsync(draft));
        clock.Advance(TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "events");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.events WHERE id = $1", draft));
        Assert.Equal(1, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.event_registrations WHERE event_id = $1", kept));
    }

    [Fact]
    public async Task AnAccountThatClosesCancelsItsEventsAndFreesItsSeatsAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // The database's own clock decides here, so the events lie ahead of it as well.
        var start = DateTimeOffset.UtcNow.AddDays(3);
        start = start > people.Api.Registration.Clock.GetUtcNow() ? start
            : people.Api.Registration.Clock.GetUtcNow().AddDays(3);
        var own = await PublishedAsync(people, asha.Client, ("startsAt", start), ("endsAt", start.AddHours(1)));
        var other = await PublishedAsync(people, bikash.Client, ("startsAt", start), ("endsAt", start.AddHours(1)));
        await DoneAsync(RegisterAsync(bikash.Client, own));
        await DoneAsync(RegisterAsync(asha.Client, other));
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        Assert.Equal((short)EventState.Cancelled, await StateAsync(own));
        Assert.Equal(["event_cancelled"], await ToldAsync(people, bikash.Client, own));
        Assert.Equal("0", await CardAsync(bikash.Client, other, "registered"));

        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.events WHERE organizer_id = $1)
                   + (SELECT count(*) FROM wecan.event_registrations WHERE user_id = $1)
            """, asha.Id));
    }

    [Fact]
    public async Task ASavedEventFollowsWhatItsReaderMaySeeAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(SavedItemsApi.SaveAsync(bikash.Client, "event", id));
        Assert.Contains("Lake clean-up",
            Assert.Single(await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client)))!.ToJsonString());
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        Assert.DoesNotContain("Lake clean-up",
            (await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client))).ToJsonString());
    }

    [Fact]
    public async Task AReportedEventIsTakenDownAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await AnnouncedAsync(asha.Client, id, "Pay me first");
        await NotFoundAsync(ReportAsync(asha.Client, id, "scam", targetType: "event"));
        var report = await ModerationApi.ReportedAsync(chandra.Client, id, "scam", "event");
        Assert.Equal($"The boat house\n{Link}\nPay me first", await StaffApi.OwnerScalarAsync<string>(
            "SELECT content_copy->>'details' FROM wecan.reports WHERE case_id = $1", report));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.DecidedAsync(staff.Client, ModerationApi.Removal(report),
            new JsonObject { ["rule"] = "scam", ["reason"] = "Asked for money" });
        await NotFoundAsync(EventsApi.GetAsync(asha.Client, id));
        await NotFoundAsync(EventsApi.GetAsync(bikash.Client, id));
        await NotFoundAsync(UpdatesAsync(bikash.Client, id));
        Assert.Equal(["event_cancelled"], (await ToldAsync(people, bikash.Client, id)).Where(told =>
            told is "event_cancelled" or "event_registered"));
    }
}
