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

/// <summary>RefusePhoto: the person learns why, may use the place again, and the files go after 30 days.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RefusePhotoTests
{
    private static JsonObject Because(string? refusal) => new() { ["refusal"] = refusal };

    private static string Refusal(Guid photoId) => $"{Checks}/{photoId}/refusal";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        var photo = await UploadedAsync(asha.Client);
        await DecidedAsync(staff.Client, Refusal(photo), Because("not_yourself"));
        var refused = Assert.Single(await ListAsync(asha.Client))!;
        Assert.Equal("refused", refused["state"]!.GetValue<string>());
        Assert.Equal("not_yourself", refused["refusal"]!.GetValue<string>());

        await people.DispatchAsync();
        var item = Assert.Single(await ItemsAsync(NotificationsAsync(asha.Client)))!;
        Assert.Equal("photo_refused", item["type"]!.GetValue<string>());
        using (var account = await GetAsync(staff.Client, Account(asha.Id)))
        {
            var action = Assert.Single((await OkAsync(account))["actions"]!.AsArray())!;
            Assert.Equal("photo_refused", action["action"]!.GetValue<string>());
            Assert.Equal("not_yourself", action["refusal"]!.GetValue<string>());
            Assert.Null(action["reason"]);
        }

        for (var i = 0; i < 4; i++)
        {
            await UploadedAsync(asha.Client);
        }

        Assert.Equal(5, people.Api.Photos.Files.Count);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(31));
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Equal(4, people.Api.Photos.Files.Count);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        var waiting = await UploadedAsync(asha.Client);
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, Refusal(waiting), Because("unclear")));

        using var staff = await StaffAsync(people.Api);
        foreach (var code in new[] { null, "", "Unclear", "ugly" })
        {
            await RefusedAsync(staff.Client, Refusal(waiting), Because(code), HttpStatusCode.BadRequest,
                "invalid_input", "refusal");
        }

        var approved = await ApprovedAsync(asha.Id);
        await RefusedAsync(staff.Client, Refusal(approved), Because("unclear"), HttpStatusCode.NotFound, "not_found");
        await LinkAsync(staff, asha.Id);
        await RefusedAsync(staff.Client, Refusal(waiting), Because("unclear"), HttpStatusCode.NotFound, "not_found");
        Assert.Equal("1 1", await StoredAsync(waiting));
    }
}
