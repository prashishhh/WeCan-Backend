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

/// <summary>ListProfilePhotos: only the caller's own, in order, with a reason for a refused one.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListProfilePhotosTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        Assert.Empty(await ListAsync(asha.Client));

        var scenery = await ApprovedAsync(asha.Id, showsFace: false);
        var face = await ApprovedAsync(asha.Id);
        var refused = await UploadedAsync(asha.Client);
        await DecidedAsync(staff.Client, $"{Checks}/{refused}/refusal", new JsonObject { ["refusal"] = "unclear" });
        var waiting = await UploadedAsync(asha.Client);
        var photos = await ListAsync(asha.Client);
        Assert.Equal([scenery, face, waiting, refused], Ids(photos));
        // The main photo is the first one with a face.
        Assert.Equal(["approved", "approved main", "waiting", "refused"], States(photos));
        Assert.Equal("unclear", photos[3]!["refusal"]!.GetValue<string>());
        Assert.Single(await ListAsync(bikash.Client));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => GetAsync(client, OwnPhotos));
    }
}
