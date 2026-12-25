using Xunit;
using static WeCan.Api.IntegrationTests.CoversApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveEventCover: the shown and the waiting cover go at once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveEventCoverTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await EventsApi.PublishedAsync(people, asha.Client);
        await ApproveAsync(staff, await SentAsync(asha.Client, EventCover(id)));
        await SentAsync(asha.Client, EventCover(id));
        Assert.Equal(["shown", "waiting"], Covers(await EventsApi.OpenedAsync(asha.Client, id)));

        await DoneAsync(RemoveAsync(asha.Client, EventCover(id)));
        await DoneAsync(RemoveAsync(asha.Client, EventCover(id)));
        Assert.Empty(Covers(await EventsApi.OpenedAsync(asha.Client, id)));
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Empty(people.Api.Photos.Files);
    }

    [Fact]
    public async Task ADeletedDraftTakesItsCoverAlongAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await EventsApi.DraftedAsync(people, asha.Client);
        await ApproveAsync(staff, await SentAsync(asha.Client, EventCover(id)));
        await DoneAsync(EventsApi.ActAsync(asha.Client, id, "cancel"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(31));
        await ModerationApi.CleanUpAsync(people.Api, "events");
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Equal(0, await OwnerScalarAsync<long>("SELECT count(*) FROM wecan.media_files WHERE subject_id = $1", id));
        Assert.Empty(people.Api.Photos.Files);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await EventsApi.AssertGuardedAsync(people, client => RemoveAsync(client, EventCover(Guid.NewGuid())));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await EventsApi.PublishedAsync(people, asha.Client);
        await ApproveAsync(staff, await SentAsync(asha.Client, EventCover(id)));
        await EventsApi.NotFoundAsync(RemoveAsync(bikash.Client, EventCover(id)));

        // An event that is over keeps the cover that people saw.
        await DoneAsync(EventsApi.ActAsync(asha.Client, id, "cancel"));
        await EventsApi.ConflictAsync(RemoveAsync(asha.Client, EventCover(id)), "event_closed");
        Assert.Equal(["shown"], Covers(await EventsApi.OpenedAsync(asha.Client, id)));
    }
}
