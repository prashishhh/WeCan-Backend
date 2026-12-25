using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Media;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PhotosApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AddProfilePhoto: a photo is stored anew and waits; bad files, a full profile and too many are refused.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AddProfilePhotoTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var response = await UploadAsync(asha.Client);
        var photo = Assert.Single(Photos(await OkAsync(response)))!;
        Assert.Equal("waiting", photo["state"]!.GetValue<string>());
        Assert.False(photo["isMain"]!.GetValue<bool>());
        Assert.False(photo["showsFace"]!.GetValue<bool>());
        Assert.Null(photo["refusal"]);
        Assert.Null(photo["replaces"]);

        // The address holds a random key that is not the photo or the person.
        var key = new Uri(photo["links"]!["large"]!.GetValue<string>()).Segments[1].TrimEnd('/');
        var stored = Assert.Single(people.Api.Photos.Files);
        Assert.Equal(stored.Key, key);
        Assert.DoesNotContain(asha.Id.ToString("N"), key, StringComparison.Ordinal);
        Assert.NotEqual(photo["id"]!.GetValue<Guid>().ToString("N"), key);
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.media_removals WHERE storage_key = $1", key));

        // A photo that waits is not enough to appear.
        using var saved = await SaveAsync(asha.Client, Answers());
        Assert.Equal(["photo"], Strings((await OkAsync(saved))["missing"]));
    }

    [Fact]
    public async Task AReplacementWaitsBesideTheApprovedPhotoAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        var old = Ids(await ListAsync(asha.Client)).Single();
        var first = await UploadedAsync(asha.Client, old);
        var photos = await ListAsync(asha.Client);
        Assert.Equal(["approved main", "waiting"], States(photos));
        Assert.Equal(old, photos[1]!["replaces"]!.GetValue<Guid>());

        // A second replacement takes the place of the first one, and a waiting photo is replaced at once.
        var second = await UploadedAsync(asha.Client, old);
        Assert.Equal([old, second], Ids(await ListAsync(asha.Client)));
        Assert.Equal("4 0", await StoredAsync(first));
        var added = await UploadedAsync(asha.Client);
        var better = await UploadedAsync(asha.Client, added);
        Assert.Equal([old, better, second], Ids(await ListAsync(asha.Client)));
        Assert.True(await IsVisibleAsync(people.Api.Registration, asha.Id));
    }

    [Fact]
    public async Task TheLastPlaceIsGivenOnceAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        for (var i = 0; i < 3; i++)
        {
            await UploadedAsync(asha.Client);
        }

        var answers = await Task.WhenAll(UploadAsync(asha.Client), UploadAsync(asha.Client), UploadAsync(asha.Client));
        Assert.Equal([200, 409, 409], answers.Select(answer => (int)answer.StatusCode).Order());
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal(4, (await ListAsync(asha.Client)).Count);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => UploadAsync(client));

        using var asha = await people.HiddenAsync();
        foreach (var (file, status, code) in new[]
        {
            ("<svg/>"u8.ToArray(), HttpStatusCode.BadRequest, "photo_not_readable"),
            ([], HttpStatusCode.BadRequest, "photo_not_readable"),
            (Picture(399, 800), HttpStatusCode.BadRequest, "photo_too_small"),
            (new byte[(10 * 1024 * 1024) + 1], HttpStatusCode.RequestEntityTooLarge, "photo_too_large")
        })
        {
            using var refused = await UploadAsync(asha.Client, file);
            await AssertProblemAsync(refused, status, code);
        }

        using (var form = new MultipartFormDataContent { { new StringContent("x"), "other" } })
        using (var nothing = await asha.Client.PostAsync(new Uri(OwnPhotos, UriKind.Relative), form))
        {
            await AssertProblemAsync(nothing, HttpStatusCode.BadRequest, "photo_not_readable");
        }

        // Another person's photo looks like one that does not exist.
        using var bikash = await people.VisibleAsync();
        var theirs = Ids(await ListAsync(bikash.Client)).Single();
        foreach (var unknown in new[] { theirs, Guid.NewGuid() })
        {
            using var missing = await UploadAsync(asha.Client, replaces: unknown);
            await AssertProblemAsync(missing, HttpStatusCode.NotFound, "not_found");
        }

        for (var i = 0; i < 4; i++)
        {
            await UploadedAsync(asha.Client);
        }

        using (var full = await UploadAsync(asha.Client))
        {
            await AssertProblemAsync(full, HttpStatusCode.Conflict, "limit_reached");
        }

        // The storage is out of order: nothing is added, and the noted key is tidied up later.
        people.Api.Photos.Works = false;
        using (var broken = await UploadAsync(bikash.Client))
        {
            await AssertProblemAsync(broken, HttpStatusCode.ServiceUnavailable, "photos_unavailable");
        }

        people.Api.Photos.IsAvailable = false;
        using (var off = await UploadAsync(bikash.Client))
        {
            await AssertProblemAsync(off, HttpStatusCode.ServiceUnavailable, "photos_unavailable");
        }

        Assert.Single(await ListAsync(bikash.Client));
        Assert.Equal(4, people.Api.Photos.Files.Count);
    }

    [Fact]
    public async Task UploadsArePerDayAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        for (var i = 0; i < PhotoRules.UploadsPerWindow; i++)
        {
            using var bad = await UploadAsync(asha.Client, [1, 2, 3]);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        using var limited = await UploadAsync(asha.Client);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(limited.Headers.RetryAfter);
    }
}
