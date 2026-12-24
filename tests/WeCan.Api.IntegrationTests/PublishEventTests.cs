using WeCan.Domain.Features.Events;
using Xunit;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>PublishEvent: staff check the first event of an organizer, and later ones go public at once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PublishEventTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client);
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PublishAsync(asha.Client, id)));
        Assert.All(answers, answer => Assert.Equal("waiting_for_check", answer));
        Assert.Equal("waiting_for_check", await CardAsync(asha.Client, id, "status"));
        await NotFoundAsync(EventsApi.GetAsync(bikash.Client, id));
        await ConflictAsync(UpdateAsync(asha.Client, id, Plan(people)), "waiting_for_check");
        Assert.True(await DecideAsync(people, id, approve: true));
        Assert.Equal("published", await CardAsync(bikash.Client, id, "status"));
        Assert.Equal("published", await PublishAsync(asha.Client, id));

        // Staff know the organizer now.
        var next = await DraftedAsync(people, asha.Client);
        Assert.Equal("published", await PublishAsync(asha.Client, next));
        Assert.Equal("published", await CardAsync(bikash.Client, next, "status"));
    }

    [Fact]
    public async Task ARefusedOneCanBeSentAgainAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client);
        await PublishAsync(asha.Client, id);
        Assert.True(await DecideAsync(people, id, approve: false));
        var refused = await OpenedAsync(asha.Client, id);
        Assert.Equal("draft", refused["card"]!["status"]!.GetValue<string>());
        Assert.Equal("Say where it is.", refused["refusal"]!.GetValue<string>());
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("venue", "The boat house, north side"))));
        Assert.Equal("waiting_for_check", await PublishAsync(asha.Client, id));
        Assert.Null((await OpenedAsync(asha.Client, id))["refusal"]);

        // Another draft does not get around the check, and the check of one that is called off ends.
        var other = await DraftedAsync(people, asha.Client);
        Assert.Equal("waiting_for_check", await PublishAsync(asha.Client, other));
        await DoneAsync(ActAsync(asha.Client, other, "cancel"));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1 AND decided_at IS NULL", other));
        Assert.Equal((short)EventState.Cancelled, await StateAsync(other));
    }

    [Fact]
    public async Task StaffCheckAgainAfterTheyRemovedOneAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var removed = await PublishedAsync(people, asha.Client);
        var clock = people.Api.Registration.Clock;
        clock.Advance(TimeSpan.FromMinutes(1));
        await StaffApi.OwnerAsync("SELECT wecan.remove_reported_content(11::smallint, $1, $2)", removed,
            clock.GetUtcNow());
        await NotFoundAsync(EventsApi.GetAsync(asha.Client, removed));
        clock.Advance(TimeSpan.FromMinutes(1));
        var next = await DraftedAsync(people, asha.Client);
        Assert.Equal("waiting_for_check", await PublishAsync(asha.Client, next));
        Assert.True(await DecideAsync(people, next, approve: true));
        Assert.Equal("published", await PublishAsync(asha.Client, await DraftedAsync(people, asha.Client)));
    }

    [Fact]
    public async Task OneThatStartsWhileItWaitsGoesBackAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client);
        await PublishAsync(asha.Client, id);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        Assert.False(await DecideAsync(people, id, approve: true));
        await ActivitiesApi.KeepTimeAsync(people);
        using var again = await people.AgainAsync(asha);
        Assert.Equal("draft", await CardAsync(again.Client, id, "status"));
        Assert.Equal(["event_check_expired"], await ToldAsync(people, again.Client, id));
        await ConflictAsync(ActAsync(again.Client, id, "publish"), "already_started");
        await DoneAsync(UpdateAsync(again.Client, id, Plan(people)));
        Assert.Equal("waiting_for_check", await PublishAsync(again.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "publish"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var cancelled = await DraftedAsync(people, asha.Client);
        await DoneAsync(ActAsync(asha.Client, cancelled, "cancel"));
        await ConflictAsync(ActAsync(asha.Client, cancelled, "publish"), "event_closed");
        var id = await DraftedAsync(people, asha.Client);
        await NotFoundAsync(ActAsync(bikash.Client, id, "publish"));

        // A draft can be written before staff approved a photo, and waits for that.
        await StaffApi.OwnerAsync("DELETE FROM wecan.media_files WHERE owner_id = $1", asha.Id);
        await ConflictAsync(ActAsync(asha.Client, id, "publish"), "profile_incomplete");
    }
}
