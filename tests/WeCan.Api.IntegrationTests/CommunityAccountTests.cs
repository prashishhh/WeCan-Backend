using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>What happens to communities without anybody's action: an account ends, time passes.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CommunityAccountTests
{
    [Fact]
    public async Task TheLongestServingAdminTakesOverAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        foreach (var guest in new[] { bikash, chandra, deepa })
        {
            await JoinedAsync(guest.Client, id);
        }

        // Chandra is an admin for longer, although Bikash is a member for longer.
        await DoneAsync(RoleAsync(asha.Client, id, chandra.Id, "admin"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        Assert.Equal("owner", await CardAsync(chandra.Client, id, "role"));
        Assert.Equal("active", await CardAsync(deepa.Client, id, "status"));
        Assert.Contains("community_role_changed", await ToldAsync(people, chandra.Client, id));
        Assert.Equal("2 1", await StandingAsync(id, asha.Id));
    }

    [Fact]
    public async Task ARequestAndAnInvitationEndWithTheAccountAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await ConnectAsync(asha, chandra);
        var id = await OpenedByStaffAsync(people, asha.Client, ("joining", "approval"));
        var draft = await DraftedAsync(bikash.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(InviteAsync(asha.Client, id, chandra.Id));
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, bikash.Email);
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, chandra.Email);
        Assert.Equal("4 1", await StandingAsync(id, bikash.Id));
        Assert.Equal("4 1", await StandingAsync(id, chandra.Id));
        Assert.DoesNotContain("community_requested", await ToldAsync(people, asha.Client, id));

        // When the deletion completes, nothing of the person is left.
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.community_members WHERE user_id = $1)
                   + (SELECT count(*) FROM wecan.communities WHERE id = $2)
            """, bikash.Id, draft));
    }

    [Fact]
    public async Task ACommunityWithoutAnOwnerClosesAfterThirtyDaysAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OwnerlessAsync(people, asha, bikash);
        await StaffApi.OwnerAsync("UPDATE wecan.communities SET read_only_at = $2 WHERE id = $1", id,
            people.Api.Registration.Clock.GetUtcNow());
        people.Api.Registration.Clock.Advance(CommunityRules.ReadOnlyFor - TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "communities");
        using var before = await people.AgainAsync(bikash);
        Assert.Equal("read_only", await CardAsync(before.Client, id, "status"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "communities");
        Assert.Equal("closed", await CardAsync(before.Client, id, "status"));
    }

    [Fact]
    public async Task LeftoversAreRemovedAfterThirtyDaysAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        var draft = await DraftedAsync(bikash.Client);
        await DoneAsync(ActAsync(bikash.Client, draft, "close"));
        await JoinedAsync(chandra.Client, id);
        await DoneAsync(ActAsync(chandra.Client, id, "leave"));
        await JoinedAsync(deepa.Client, id);
        await DoneAsync(RemoveAsync(asha.Client, id, deepa.Id));
        var (_, check) = await SentToStaffAsync(deepa.Client);
        await StaffApi.OwnerAsync("SELECT wecan.decide_check($1, false, 'No', NULL, $2)", check,
            people.Api.Registration.Clock.GetUtcNow());
        people.Api.Registration.Clock.Advance(CommunityRules.LeftoversKeptFor);
        await ModerationApi.CleanUpAsync(people.Api, "communities");
        await ModerationApi.CleanUpAsync(people.Api, "content checks");
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.communities WHERE id = $1)
                   + (SELECT count(*) FROM wecan.community_members WHERE community_id = $2 AND user_id = $3)
            """, draft, id, chandra.Id));

        // A removal is remembered, and a decided check for a year.
        Assert.Equal("5 1", await StandingAsync(id, deepa.Id));
        Assert.Equal(1, await CheckAsync());
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(340));
        await ModerationApi.CleanUpAsync(people.Api, "content checks");
        Assert.Equal(0, await CheckAsync());

        Task<long> CheckAsync() => people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE id = $1", check);
    }

    [Fact]
    public async Task ASavedCommunityFollowsWhatItsReaderMaySeeAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await DoneAsync(SavedItemsApi.SaveAsync(bikash.Client, "community", id));
        Assert.Contains("Lakeside walkers", (await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client))).ToJsonString());
        Assert.False(await ChangedAsync(asha.Client, id, Plan(("visibility", "invite_only"))));
        Assert.DoesNotContain("Lakeside walkers",
            (await ItemsAsync(SavedItemsApi.ListAsync(bikash.Client))).ToJsonString());
    }

    [Fact]
    public async Task AReportedCommunityIsTakenDownAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await NotFoundAsync(ReportAsync(asha.Client, id, "scam", targetType: "community"));
        var report = await ModerationApi.ReportedAsync(chandra.Client, id, "scam", "community");
        Assert.Equal("Lakeside walkers", await StaffApi.OwnerScalarAsync<string>(
            "SELECT content_copy->>'title' FROM wecan.reports WHERE case_id = $1", report));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.DecidedAsync(staff.Client, ModerationApi.Removal(report),
            new JsonObject { ["rule"] = "scam", ["reason"] = "Asked for money" });
        await NotFoundAsync(CommunitiesApi.GetAsync(asha.Client, id));
        await NotFoundAsync(CommunitiesApi.GetAsync(bikash.Client, id));
    }
}
