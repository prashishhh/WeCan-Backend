using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Posts and replies after a report, the end of an account and the passing of time.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CommunityPostAccountTests
{
    [Fact]
    public async Task AReportedTextIsTakenDownAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        var reply = await SavedAsync(ReplyAsync(bikash.Client, post, "Pay me first"));
        await NotFoundAsync(ReportAsync(asha.Client, post, "scam", targetType: "community_post"));
        await NotFoundAsync(ReportAsync(bikash.Client, reply, "scam", targetType: "community_reply"));
        await NotFoundAsync(ReportAsync(bikash.Client, reply, "scam", targetType: "community_post"));
        var first = await ModerationApi.ReportedAsync(chandra.Client, reply, "scam", "community_reply");
        var second = await ModerationApi.ReportedAsync(chandra.Client, post, "scam", "community_post");
        Assert.Equal("Pay me first", await StaffApi.OwnerScalarAsync<string>(
            "SELECT content_copy->>'text' FROM wecan.reports WHERE case_id = $1", first));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await RemovedAsync(first);
        Assert.Equal([null], await ReadRepliesAsync(chandra.Client, post));
        await RemovedAsync(second);
        await NotFoundAsync(PostOfAsync(asha.Client, post));

        Task RemovedAsync(Guid report) => ModerationApi.DecidedAsync(staff.Client, ModerationApi.Removal(report),
            new JsonObject { ["rule"] = "scam", ["reason"] = "Asked for money" });
    }

    [Fact]
    public async Task ADeletedAccountLeavesNoWordsAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var post = await SavedAsync(PostAsync(bikash.Client, id));
        await SavedAsync(ReplyAsync(bikash.Client, post, "Hello?"));
        await SavedAsync(ReplyAsync(asha.Client, post, "Yes"));
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, bikash.Email);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        using var later = await people.AgainAsync(asha);
        Assert.Null((await ReadAsync(later.Client, post))["text"]);
        Assert.Equal(2, (await ReadRepliesAsync(later.Client, post)).Count);
        Assert.Contains("Yes", await ReadRepliesAsync(later.Client, post));
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.community_posts WHERE author_id = $1)
                   + (SELECT count(*) FROM wecan.community_replies WHERE author_id = $1)
            """, bikash.Id));
    }

    [Fact]
    public async Task ADeletedPostWithoutRepliesIsForgottenAfterThirtyDaysAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        var answered = await SavedAsync(PostAsync(asha.Client, id));
        var alone = await SavedAsync(PostAsync(asha.Client, id));
        await SavedAsync(ReplyAsync(asha.Client, answered));
        await DoneAsync(DeleteReplyAsync(asha.Client, await SavedAsync(ReplyAsync(asha.Client, alone))));
        await DoneAsync(DeletePostAsync(asha.Client, answered));
        await DoneAsync(DeletePostAsync(asha.Client, alone));
        people.Api.Registration.Clock.Advance(CommunityRules.LeftoversKeptFor - TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "community posts");
        Assert.Equal(2, await LeftAsync());
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "community posts");
        Assert.Equal(1, await LeftAsync());

        Task<long> LeftAsync() => people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.community_posts WHERE community_id = $1", id);
    }
}
