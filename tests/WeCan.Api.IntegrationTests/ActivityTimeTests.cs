using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WeCan.Api.Features.Plans.KeepPlanTime;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>What happens to activities without anybody's action.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ActivityTimeTests
{
    [Fact]
    public async Task EveryoneIsRemindedOnceAndTheActivityCompletesAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var clock = people.Api.Registration.Clock;
        clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        await KeepTimeAsync(people);
        using var before = await people.AgainAsync(bikash);
        Assert.Empty(await ToldAsync(people, before.Client, id));
        clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(KeepTimeAsync(people), KeepTimeAsync(people));
        Assert.Equal(["activity_reminder"], await ToldAsync(people, before.Client, id));
        using var host = await people.AgainAsync(asha);
        Assert.Equal(["activity_reminder"], await ToldAsync(people, host.Client, id));

        clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromHours(3));
        var services = people.Api.Registration.Host.Services.GetRequiredService<IServiceScopeFactory>();
        using var service = new PlanTimeService(services, NullLogger<PlanTimeService>.Instance);
        Assert.True(await service.RunOnceAsync(CancellationToken.None));
        Assert.Equal((short)ActivityState.Completed, await StateAsync(people, id));
        using var after = await people.AgainAsync(bikash);
        var opened = await OpenedAsync(after.Client, id);
        Assert.Equal("completed", opened["card"]!["status"]!.GetValue<string>());
        var chat = opened["conversationId"]!.GetValue<Guid>();
        await ChatApi.WrittenAsync(after.Client, chat, "That was great!");
        clock.Advance(ActivityRules.ChatStaysOpen);
        using var last = await people.AgainAsync(bikash);
        await ChatApi.AssertReadOnlyAsync(last.Client, chat);
    }

    [Fact]
    public async Task LeftoversAreRemovedAfterThirtyDaysAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var draft = await DraftedAsync(people, asha.Client);
        var kept = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, kept);
        await JoinedAsync(chandra.Client, kept);
        await DoneAsync(ActAsync(chandra.Client, kept, "leave"));
        await DoneAsync(ActAsync(asha.Client, draft, "cancel"));
        await DoneAsync(ActAsync(asha.Client, kept, "cancel"));
        var clock = people.Api.Registration.Clock;
        clock.Advance(ActivityRules.LeftoversKeptFor - TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "activities");
        Assert.Equal((short)ActivityState.Cancelled, await StateAsync(people, draft));
        clock.Advance(TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "activities");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.activities WHERE id = $1", draft));
        Assert.Equal(1, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.activity_members WHERE activity_id = $1", kept));
    }

    [Fact]
    public async Task AnAccountThatClosesCancelsItsPlansAndFreesItsSeatsAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // The database's own clock decides here, so the plans lie ahead of it as well.
        var start = DateTimeOffset.UtcNow.AddDays(3);
        start = start > people.Api.Registration.Clock.GetUtcNow() ? start
            : people.Api.Registration.Clock.GetUtcNow().AddDays(3);
        var own = await PublishedAsync(people, asha.Client, ("startsAt", start), ("endsAt", start.AddHours(1)));
        var other = await PublishedAsync(people, bikash.Client, ("startsAt", start), ("endsAt", start.AddHours(1)),
            ("capacity", 2));
        await JoinedAsync(bikash.Client, own);
        await JoinedAsync(asha.Client, other);
        var chat = await ChatOfAsync(bikash.Client, own);
        await ChatApi.WrittenAsync(asha.Client, chat, "See you there");
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        Assert.Equal((short)ActivityState.Cancelled, await StateAsync(people, own));
        Assert.Equal((short)ActivityMemberState.Withdrawn, await MemberStateAsync(people, other, asha.Id));
        Assert.Contains("activity_cancelled", await ToldAsync(people, bikash.Client, own));
        Assert.Equal(1, (await OpenedAsync(bikash.Client, other))["card"]!["going"]!.GetValue<int>());

        // The chat stays for the others, without the activity and the words of the person who is gone.
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.activities WHERE host_id = $1)
                   + (SELECT count(*) FROM wecan.activity_members WHERE user_id = $1)
            """, asha.Id));
        using var later = await people.AgainAsync(bikash);
        var left = await ChatApi.ChatAsync(later.Client, chat);
        Assert.Null(left["activity"]!["title"]);
        Assert.Equal([null], await ChatApi.TextsAsync(later.Client, chat));
    }

    [Fact]
    public async Task ASavedActivityFollowsWhatItsReaderMaySeeAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(SavedItemsApi.SaveAsync(bikash.Client, "activity", id));
        var card = Assert.Single(await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client)))!;
        Assert.Contains("Morning walk", card.ToJsonString());
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        Assert.DoesNotContain("Morning walk",
            (await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client))).ToJsonString());
    }

    [Fact]
    public async Task AReportedActivityIsTakenDownAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("costNote", "Pay me first"));
        await JoinedAsync(bikash.Client, id);
        await NotFoundAsync(ReportAsync(asha.Client, id, "scam", targetType: "activity"));
        var report = await ModerationApi.ReportedAsync(chandra.Client, id, "scam", "activity");
        Assert.Equal("The north gate\nPay me first", await StaffApi.OwnerScalarAsync<string>(
            "SELECT content_copy->>'details' FROM wecan.reports WHERE case_id = $1", report));
        await StaffApi.OwnerAsync("SELECT wecan.remove_reported_content(7::smallint, $1, $2)", id,
            people.Api.Registration.Clock.GetUtcNow());
        await NotFoundAsync(ActivitiesApi.GetAsync(asha.Client, id));
        await NotFoundAsync(ActivitiesApi.GetAsync(bikash.Client, id));
        Assert.Contains("activity_cancelled", await ToldAsync(people, bikash.Client, id));
    }
}
