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

/// <summary>RemoveProfilePhoto: the files go, and a profile without a face is hidden.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveProfilePhotoTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        var main = Ids(await ListAsync(asha.Client)).Single();
        var other = await ApprovedAsync(asha.Id, showsFace: false);
        var replacement = await UploadedAsync(asha.Client, main);
        using (var gone = await TakeAwayAsync(asha.Client, other))
        {
            Assert.Equal([main, replacement], Ids(Photos(await OkAsync(gone))));
        }

        Assert.True(await IsVisibleAsync(people.Api.Registration, asha.Id));

        // The replacement gets the place and still waits, so nothing with a face is left to show.
        using (var last = await TakeAwayAsync(asha.Client, main))
        {
            var left = Assert.Single(Photos(await OkAsync(last)))!;
            Assert.Equal(replacement, left["id"]!.GetValue<Guid>());
            Assert.Null(left["replaces"]);
        }

        Assert.Equal("1 1", await StoredAsync(replacement));
        Assert.False(await IsVisibleAsync(people.Api.Registration, asha.Id));
        using var profile = await DiscoveryProfileApi.ReadAsync(asha.Client);
        Assert.Equal(["photo"], Strings((await OkAsync(profile))["missing"]));
    }

    [Fact]
    public async Task ADeletedAccountLeavesNoPhotoAndNoFileAsync()
    {
        await using var people = new ConnectionsApi(DiscoveryProfileApi.Scope + " account:delete");
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        await UploadedAsync(asha.Client);
        await UploadedAsync(asha.Client);
        await UploadedAsync(bikash.Client);
        using (var requested = await AccountDeletionApi.RequestAsync(asha.Client))
        {
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        }

        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(31));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.media_files WHERE owner_id = $1", asha.Id));
        // The storage does not answer at first. The files stay noted and go with the next run.
        people.Api.Photos.Works = false;
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Equal(3, people.Api.Photos.Files.Count);
        people.Api.Photos.Works = true;
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Single(people.Api.Photos.Files);
    }

    [Fact]
    public async Task ShowingAndRemovingTheLastPhotoNeverLeaveAFacelessProfileAsync()
    {
        await using var people = new ConnectionsApi();
        for (var i = 0; i < 5; i++)
        {
            using var asha = await people.VisibleAsync();
            var document = await AppearAsync(asha.Client);
            using (var hidden = await VisibilityAsync(asha.Client, visible: false))
            {
                await OkAsync(hidden);
            }

            var photo = Ids(await ListAsync(asha.Client)).Single();
            var both = await Task.WhenAll(VisibilityAsync(asha.Client, visible: true, document),
                TakeAwayAsync(asha.Client, photo));
            Array.ForEach(both, answer => answer.Dispose());
            Assert.False(await IsVisibleAsync(people.Api.Registration, asha.Id));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => TakeAwayAsync(client, Guid.NewGuid()));

        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        var theirs = Ids(await ListAsync(bikash.Client)).Single();
        var gone = await ApprovedAsync(asha.Id);
        using (var removed = await TakeAwayAsync(asha.Client, gone))
        {
            Assert.Empty(Photos(await OkAsync(removed)));
        }

        foreach (var id in new[] { theirs, gone, Guid.NewGuid() })
        {
            using var missing = await TakeAwayAsync(asha.Client, id);
            await AssertProblemAsync(missing, HttpStatusCode.NotFound, "not_found");
        }

        Assert.Equal("2 1", await StoredAsync(theirs));
    }
}
