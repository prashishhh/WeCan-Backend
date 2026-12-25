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

/// <summary>OrderProfilePhotos: every photo is named once, and the first approved one shows the person's face.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class OrderProfilePhotosTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        var one = await ApprovedAsync(asha.Id);
        var two = await ApprovedAsync(asha.Id);
        var three = await UploadedAsync(asha.Client);
        var replacement = await UploadedAsync(asha.Client, one);

        // A waiting photo may come first: others do not see it yet.
        using var ordered = await OrderAsync(asha.Client, three, two, one);
        var photos = Photos(await OkAsync(ordered));
        Assert.Equal([three, two, one, replacement], Ids(photos));
        Assert.Equal(["waiting", "approved main", "approved", "waiting"], States(photos));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => OrderAsync(client, Guid.NewGuid()));

        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        var face = await ApprovedAsync(asha.Id);
        var scenery = await ApprovedAsync(asha.Id, showsFace: false);
        var theirs = Ids(await ListAsync(bikash.Client)).Single();
        foreach (var order in new Guid[][] { [], [face], [face, face], [face, theirs], [face, scenery, theirs] })
        {
            using var refused = await OrderAsync(asha.Client, order);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
        }

        using (var faceless = await OrderAsync(asha.Client, scenery, face))
        {
            await AssertProblemAsync(faceless, HttpStatusCode.Conflict, "first_photo_needs_face");
        }

        Assert.Equal([face, scenery], Ids(await ListAsync(asha.Client)));
    }
}
