using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PhotosApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemovePhoto: one photo goes, its person learns the rule, and the report about it is answered.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemovePhotoTests
{
    private static string Taken(Guid photoId) => $"{Checks}/{photoId}/removal";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var main = Ids(await ListAsync(bikash.Client)).Single();
        var bad = await ApprovedAsync(bikash.Id, showsFace: false);
        var caseId = await ReportedAsync(asha.Client, bikash.Id, "objectionable_content");
        using (var opened = await GetAsync(staff.Client, $"{Reports}/{caseId}"))
        {
            var found = await OkAsync(opened);
            Assert.Equal([main, bad], Ids(Photos(found)));
            Assert.Equal(2, found["reports"]![0]!["copy"]!["photoIds"]!.AsArray().Count);
        }

        await DecidedAsync(staff.Client, Taken(bad), Decision("objectionable_content", caseId));
        Assert.Equal([main], Ids(await ListAsync(bikash.Client)));
        Assert.True(await IsVisibleAsync(people.Api.Registration, bikash.Id));
        Assert.Equal("closed 2 0", await CaseStateAsync(caseId));
        Assert.Equal($"16 {staff.Id} 5 {Why}", await LastDecisionAsync(bikash.Id));

        await people.DispatchAsync();
        var item = Assert.Single(await ItemsAsync(NotificationsAsync(bikash.Client)))!;
        using (var response = await GetAsync(bikash.Client, $"{Notices}/{item["subjectId"]}"))
        {
            Assert.Equal("photo", (await OkAsync(response))["removedType"]!.GetValue<string>());
        }

        // Staff still see what was reported. Without a case, and for the last photo with a face, it works as well.
        using (var kept = await GetAsync(staff.Client, $"{Reports}/{caseId}"))
        {
            Assert.Equal(["approved", "removed"],
                Photos(await OkAsync(kept)).Select(photo => photo!["state"]!.GetValue<string>()));
        }

        await DecidedAsync(staff.Client, Taken(main), Decision("impersonation"));
        Assert.False(await IsVisibleAsync(people.Api.Registration, bikash.Id));
    }

    [Fact]
    public async Task AReportedPhotoIsRemovedAndKeptUntilTheReportIsForgottenAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var photo = await UploadedAsync(bikash.Client);
        // Nobody else sees a waiting photo, so nobody can report one.
        using (var unseen = await SafetyApi.ReportAsync(asha.Client, photo, targetType: "photo"))
        {
            await AssertProblemAsync(unseen, HttpStatusCode.NotFound, "not_found");
        }

        await DecidedAsync(staff.Client, $"{Checks}/{photo}/approval", new JsonObject { ["showsFace"] = false });
        var caseId = await ReportedAsync(asha.Client, photo, targetType: "photo");
        using (var own = await SafetyApi.ReportAsync(bikash.Client, photo, targetType: "photo"))
        {
            await AssertProblemAsync(own, HttpStatusCode.NotFound, "not_found");
        }

        // Its person takes it away before staff looked. The report still shows it.
        using (var gone = await TakeAwayAsync(bikash.Client, photo))
        {
            await OkAsync(gone);
        }

        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Single(people.Api.Photos.Files);
        using (var opened = await GetAsync(staff.Client, $"{Reports}/{caseId}"))
        {
            var found = await OkAsync(opened);
            Assert.Equal("photo", found["targetType"]!.GetValue<string>());
            Assert.Equal([photo], Ids(Photos(found)));
        }

        await DecidedAsync(staff.Client, Removal(caseId), Decision());
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(366));
        await ModerationApi.CleanUpAsync(people.Api, "report copies");
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Empty(people.Api.Photos.Files);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var photo = Ids(await ListAsync(bikash.Client)).Single();
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, Taken(photo), Decision()));

        using var staff = await StaffAsync(people.Api);
        await RefusedAsync(staff.Client, Taken(photo), Decision("rude"), HttpStatusCode.BadRequest, "invalid_input",
            "rule");
        await RefusedAsync(staff.Client, Taken(photo), Decision(reason: " "), HttpStatusCode.BadRequest,
            "invalid_input", "reason");
        // A case about somebody else is not answered by it.
        var other = await ReportedAsync(bikash.Client, asha.Id);
        await RefusedAsync(staff.Client, Taken(photo), Decision(caseId: other), HttpStatusCode.NotFound, "not_found");
        var waiting = await UploadedAsync(bikash.Client);
        await RefusedAsync(staff.Client, Taken(waiting), Decision(), HttpStatusCode.NotFound, "not_found");
        await LinkAsync(staff, bikash.Id);
        await RefusedAsync(staff.Client, Taken(photo), Decision(), HttpStatusCode.NotFound, "not_found");
        Assert.Equal("2 1", await StoredAsync(photo));
        Assert.Equal("open 0 1", await CaseStateAsync(other));
    }
}
