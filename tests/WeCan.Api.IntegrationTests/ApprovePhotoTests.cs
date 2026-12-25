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

/// <summary>ApprovePhoto: others see the photo from then on, and the only one with a face is never lost to it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ApprovePhotoTests
{
    private static JsonObject Face(bool shows = true) => new() { ["showsFace"] = shows };

    private static string Approval(Guid photoId) => $"{Checks}/{photoId}/approval";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        var photo = await UploadedAsync(asha.Client);
        await DecidedAsync(staff.Client, Approval(photo), Face());
        Assert.Equal(["approved main"], States(await ListAsync(asha.Client)));
        Assert.Equal($"14 {staff.Id} 0", await LastDecisionAsync(asha.Id));
        await AppearAsync(asha.Client);

        await people.DispatchAsync();
        var item = Assert.Single(await ItemsAsync(NotificationsAsync(asha.Client)))!;
        Assert.Equal("photo_approved", item["type"]!.GetValue<string>());
        Assert.Equal(photo, item["subjectId"]!.GetValue<Guid>());

        // A replacement takes the place of the old photo, which goes, and the profile stays visible throughout.
        var second = await UploadedAsync(asha.Client);
        await DecidedAsync(staff.Client, Approval(second), Face());
        var better = await UploadedAsync(asha.Client, photo);
        await DecidedAsync(staff.Client, Approval(better), Face());
        Assert.Equal([better, second], Ids(await ListAsync(asha.Client)));
        Assert.Equal("4 0", await StoredAsync(photo));
        Assert.True(await IsVisibleAsync(people.Api.Registration, asha.Id));

        using var record = await GetAsync(staff.Client, $"{Checks}/{better}");
        Assert.Equal("approved", (await OkAsync(record))["photo"]!["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task TwoDecisionsAtOnceCountOnceAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        var photo = await UploadedAsync(asha.Client);
        var answers = await Task.WhenAll(PostAsync(staff.Client, Approval(photo), Face()),
            PostAsync(staff.Client, $"{Checks}/{photo}/refusal", new JsonObject { ["refusal"] = "unclear" }));
        Assert.Equal([204, 404], answers.Select(answer => (int)answer.StatusCode).Order());
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal(1, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_actions WHERE photo_id = $1", photo));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        var main = Ids(await ListAsync(asha.Client)).Single();
        var waiting = await UploadedAsync(asha.Client, main);
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, Approval(waiting), Face()));

        using var staff = await StaffAsync(people.Api);
        await RefusedAsync(staff.Client, Approval(waiting), [], HttpStatusCode.BadRequest, "invalid_input",
            "showsFace");
        // Scenery cannot take the place of the only photo with a face.
        await RefusedAsync(staff.Client, Approval(waiting), Face(shows: false), HttpStatusCode.Conflict,
            "main_photo_needs_face");
        await RefusedAsync(staff.Client, Approval(main), Face(), HttpStatusCode.NotFound, "not_found");
        await LinkAsync(staff, asha.Id);
        await RefusedAsync(staff.Client, Approval(waiting), Face(), HttpStatusCode.NotFound, "not_found");
        Assert.Equal(["approved main", "waiting"], States(await ListAsync(asha.Client)));
        Assert.True(await IsVisibleAsync(people.Api.Registration, asha.Id));
    }
}
