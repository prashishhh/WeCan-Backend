using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.CoversApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SetCommunityCover: the owner and admins change it, and it goes with the account that added it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SetCommunityCoverTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        await DoneAsync(CommunitiesApi.RoleAsync(asha.Client, id, bikash.Id, "admin"));

        // Both of them see what waits, whoever added it. The one who did is told.
        var cover = await SentAsync(bikash.Client, CommunityCover(id));
        Assert.Equal(["waiting"], Covers(await CommunitiesApi.OpenedAsync(asha.Client, id)));
        Assert.Equal(["waiting"], Covers(await CommunitiesApi.OpenedAsync(bikash.Client, id)));
        Assert.Empty(Covers(await CommunitiesApi.OpenedAsync(chandra.Client, id)));
        await ApproveAsync(staff, cover);
        Assert.Equal(["shown"], Covers(await CommunitiesApi.OpenedAsync(chandra.Client, id)));
        Assert.Contains("community_cover_approved", await ActivitiesApi.ToldAsync(people, bikash.Client, id));
        Assert.DoesNotContain("community_cover_approved", await ActivitiesApi.ToldAsync(people, asha.Client, id));

        // The owner replaces the picture of the admin.
        await ApproveAsync(staff, await SentAsync(asha.Client, CommunityCover(id)));
        Assert.Equal("4 0", await PhotosApi.StoredAsync(cover));
        Assert.Equal(["shown"], Covers(await CommunitiesApi.OpenedAsync(chandra.Client, id)));
    }

    [Fact]
    public async Task AReportShowsTheCoverAndRemovalTakesItAwayAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        await DoneAsync(CommunitiesApi.RoleAsync(asha.Client, id, bikash.Id, "admin"));
        var cover = await SentAsync(bikash.Client, CommunityCover(id));
        await DoneAsync(SavedItemsApi.SaveAsync(chandra.Client, "community", id));
        Assert.Null(await SavedCoverAsync(chandra.Client));
        await ApproveAsync(staff, cover);
        Assert.NotNull(await SavedCoverAsync(chandra.Client));

        // The report is about the owner, while an admin added the cover. It is not reported on its own.
        await CommunitiesApi.NotFoundAsync(ReportAsync(chandra.Client, cover, targetType: "photo"));
        var caseId = await ReportedAsync(chandra.Client, id, "objectionable_content", "community");
        await DoneAsync(RemoveAsync(bikash.Client, CommunityCover(id)));
        await CleanUpAsync(people.Api, "photos");
        Assert.Single(people.Api.Photos.Files);
        using (var response = await DiscoveryProfileApi.GetAsync(staff.Client, $"{ModerationApi.Reports}/{caseId}"))
        {
            var found = await AccountNamesApi.OkAsync(response);
            Assert.Contains(cover, PhotosApi.Ids(PhotosApi.Photos(found)));
            Assert.Equal(cover, found["reports"]![0]!["copy"]!["coverId"]!.GetValue<Guid>());
        }

        // Taking only the cover away answers the case about the community.
        var next = await SentAsync(bikash.Client, CommunityCover(id));
        await ApproveAsync(staff, next);
        await DecidedAsync(staff.Client, $"{PhotosApi.Checks}/{next}/removal",
            Decision("objectionable_content", caseId));
        Assert.Equal("closed 2 0", await CaseStateAsync(caseId));
        Assert.Empty(Covers(await CommunitiesApi.OpenedAsync(chandra.Client, id)));

        // Removing the community takes its cover along.
        var last = await SentAsync(asha.Client, CommunityCover(id));
        await ApproveAsync(staff, last);
        var second = await ReportedAsync(chandra.Client, id, "scam", "community");
        await DecidedAsync(staff.Client, Removal(second), Decision("scam"));
        Assert.Equal("4 0", await PhotosApi.StoredAsync(last));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        await CommunitiesApi.AssertGuardedAsync(people, client => SetAsync(client, CommunityCover(Guid.NewGuid())));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        await DoneAsync(CommunitiesApi.RoleAsync(asha.Client, id, bikash.Id, "moderator"));
        await CommunitiesApi.RoleRequiredAsync(SetAsync(bikash.Client, CommunityCover(id)));
        await CommunitiesApi.RoleRequiredAsync(SetAsync(chandra.Client, CommunityCover(id)));

        // Nobody learns of a hidden community from it.
        using var dilip = await people.VisibleAsync();
        var hidden = await CommunitiesApi.OpenedByStaffAsync(people, dilip.Client, ("visibility", "invite_only"),
            ("joining", "approval"));
        await CommunitiesApi.NotFoundAsync(SetAsync(chandra.Client, CommunityCover(hidden)));
        using (var bad = await SetAsync(asha.Client, CommunityCover(id), [1, 2, 3]))
        {
            await DiscoveryProfileApi.AssertProblemAsync(bad, HttpStatusCode.BadRequest, "photo_not_readable");
        }

        await DoneAsync(CommunitiesApi.ActAsync(asha.Client, id, "close"));
        await CommunitiesApi.ConflictAsync(SetAsync(asha.Client, CommunityCover(id)), "community_closed");
        Assert.Empty(people.Api.Photos.Files);
    }
}
