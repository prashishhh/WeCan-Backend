using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.Storage;
using WeCan.Infrastructure.Features.Media.Storage;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PhotosApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>OpenStoredPhoto: a folder's addresses work until they end, and production serves nothing.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class OpenStoredPhotoTests
{
    private static readonly string Key = new('a', 32);
    private static readonly ProcessedPhoto Photo = new("small"u8.ToArray(), "large"u8.ToArray());

    [Fact]
    public async Task SuccessAsync()
    {
        var folder = Directory.CreateTempSubdirectory("wecan-photos-").FullName;
        var clock = new RegistrationApi.ManualClock(new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero));
        var storage = new FolderPhotoStorage(folder, new Uri("http://127.0.0.1:5080/"), clock);
        Assert.True(await storage.SaveAsync(Key, Photo, CancellationToken.None));
        await using var api = new SignInApi(services: services => services.AddSingleton<IStoredPhotoFiles>(storage));
        using var anonymous = api.Registration.Host.CreateClient();
        var links = storage.Links(Key);
        Assert.Equal("http://127.0.0.1:5080", links.Large.GetLeftPart(UriPartial.Authority));
        using (var opened = await GetAsync(anonymous, links.Large.PathAndQuery))
        {
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
            Assert.Equal("image/jpeg", opened.Content.Headers.ContentType?.MediaType);
            Assert.Equal("nosniff", opened.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("large", await opened.Content.ReadAsStringAsync());
        }

        // The signature fits one key, one size and one end.
        foreach (var changed in new[]
        {
            links.Large.PathAndQuery.Replace("/large", "/small", StringComparison.Ordinal),
            links.Large.PathAndQuery.Replace("aaa/", "aab/", StringComparison.Ordinal),
            links.Large.PathAndQuery.Replace("expires=", "expires=9", StringComparison.Ordinal),
            links.Large.PathAndQuery[..^1], links.Large.AbsolutePath, "/api/v1/media/..%2F..%2Fetc/large?expires=1"
        })
        {
            using var refused = await GetAsync(anonymous, changed);
            await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
        }

        clock.Advance(TimeSpan.FromMinutes(61));
        using (var ended = await GetAsync(anonymous, links.Large.PathAndQuery))
        {
            await AssertProblemAsync(ended, HttpStatusCode.NotFound, "not_found");
        }

        Assert.True(await storage.DeleteAsync(Key, CancellationToken.None));
        Assert.True(await storage.DeleteAsync(Key, CancellationToken.None));
        Assert.Empty(Directory.GetFiles(folder));
        Directory.Delete(folder);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        using var anonymous = api.Registration.Host.CreateClient();
        using var nothing = await GetAsync(anonymous, $"/api/v1/media/{Key}/large?expires=9999999999&signature=00");
        await AssertProblemAsync(nothing, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public void AFolderIsRefusedInProduction()
    {
        using var host = TokenServerHost.Create(null, ("PhotoStorage:Folder", "/tmp/photos"));
        Assert.Contains("PhotoStorage:Folder", Assert.Throws<InvalidOperationException>(host.CreateClient).Message,
            StringComparison.Ordinal);
    }
}
