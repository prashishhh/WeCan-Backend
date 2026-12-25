using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>What happens to listings without anybody's action.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class OpportunityTimeTests
{
    [Fact]
    public async Task ThePublisherIsToldOnceAndTheListingExpiresAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var clock = people.Api.Registration.Clock;
        var id = await PublishedAsync(people, asha.Client, ("deadline", clock.GetUtcNow().AddDays(2)));
        clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        await ActivitiesApi.KeepTimeAsync(people);
        using var before = await people.AgainAsync(asha);
        Assert.Empty(await ToldAsync(people, before.Client, id));
        clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(ActivitiesApi.KeepTimeAsync(people), ActivitiesApi.KeepTimeAsync(people));
        Assert.Equal(["opportunity_closing"], await ToldAsync(people, before.Client, id));

        // More time takes the notification back and brings a new one later.
        await UpdatedAsync(before.Client, id, ("deadline", clock.GetUtcNow().AddDays(3)));
        Assert.Empty(await ToldAsync(people, before.Client, id));
        clock.Advance(TimeSpan.FromDays(2));
        await ActivitiesApi.KeepTimeAsync(people);
        using var after = await people.AgainAsync(asha);
        Assert.Equal(["opportunity_closing"], await ToldAsync(people, after.Client, id));
        clock.Advance(TimeSpan.FromDays(1));
        await ActivitiesApi.KeepTimeAsync(people);
        using var last = await people.AgainAsync(asha);
        Assert.Equal("expired", await CardAsync(last.Client, id, "status"));
        Assert.Empty(await ToldAsync(people, last.Client, id));
    }

    [Fact]
    public async Task OneThatIsToCloseWhileItWaitsIsNotDecidedAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var clock = people.Api.Registration.Clock;
        var fresh = await DraftedAsync(asha.Client, ("deadline", clock.GetUtcNow().AddHours(1)));
        await PublishAsync(asha.Client, fresh);
        var known = await PublishedAsync(people, asha.Client, ("deadline", clock.GetUtcNow().AddHours(1)));
        await UpdatedAsync(asha.Client, known, ("deadline", clock.GetUtcNow().AddHours(1)), ("title", "New title"));
        clock.Advance(TimeSpan.FromHours(1));
        Assert.False(await DecideAsync(people, fresh, approve: true));
        await ActivitiesApi.KeepTimeAsync(people);
        using var again = await people.AgainAsync(asha);
        Assert.Equal("draft", await CardAsync(again.Client, fresh, "status"));
        Assert.Equal("expired", await CardAsync(again.Client, known, "status"));
        Assert.Equal(["opportunity_check_expired"], await ToldAsync(people, again.Client, fresh));
        // The change goes with the listing that others knew.
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1 AND decided_at IS NULL", known));
    }

    [Fact]
    public async Task AClosedDraftIsRemovedAfterThirtyDaysAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var draft = await DraftedAsync(asha.Client);
        var kept = await PublishedAsync(people, asha.Client);
        await DoneAsync(ActAsync(asha.Client, draft, "close"));
        await DoneAsync(ActAsync(asha.Client, kept, "close"));
        var clock = people.Api.Registration.Clock;
        clock.Advance(OpportunityRules.LeftoversKeptFor - TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "opportunities");
        Assert.Equal((short)OpportunityState.Closed, await StateAsync(draft));
        clock.Advance(TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "opportunities");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.opportunities WHERE id = $1", draft));
        Assert.Equal((short)OpportunityState.Closed, await StateAsync(kept));
    }

    [Fact]
    public async Task AnAccountThatClosesClosesItsListingsAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var shown = await PublishedAsync(people, asha.Client);
        var changed = await PublishedAsync(people, asha.Client);
        await UpdatedAsync(asha.Client, changed, ("title", "Another text"));
        var waiting = await DraftedAsync(asha.Client);
        await PublishAsync(asha.Client, waiting);
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        Assert.Equal((short)OpportunityState.Closed, await StateAsync(shown));
        Assert.Equal((short)OpportunityState.Closed, await StateAsync(changed));
        Assert.Equal((short)OpportunityState.Waiting, await StateAsync(waiting));
        Assert.False(await DecideAsync(people, waiting, approve: true));

        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.opportunities WHERE publisher_id = $1)
                   + (SELECT count(*) FROM wecan.content_checks WHERE owner_id = $1)
            """, asha.Id));
    }

    [Fact]
    public async Task ASavedListingFollowsWhatItsReaderMaySeeAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(SavedItemsApi.SaveAsync(bikash.Client, "opportunity", id));
        Assert.Contains("Photographer wanted",
            Assert.Single(await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client)))!.ToJsonString());
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        Assert.DoesNotContain("Photographer wanted",
            (await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client))).ToJsonString());
    }
}
