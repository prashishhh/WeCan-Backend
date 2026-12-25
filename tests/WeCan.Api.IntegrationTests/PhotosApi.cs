using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SkiaSharp;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.Storage;
using static WeCan.Api.IntegrationTests.AccountNamesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that add, order and remove a person's own photos, and photos that exist without them.</summary>
internal static class PhotosApi
{
    public const string OwnPhotos = "/api/v1/discovery/profile/photos";
    public const string Checks = "/api/v1/staff/photos";

    /// <summary>A picture in one color.</summary>
    public static byte[] Picture(int width = 600, int height = 800, SKColor? color = null,
        SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color ?? SKColors.SteelBlue);
        using var encoded = bitmap.Encode(format, 90);
        return encoded.ToArray();
    }

    public static async Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[]? file = null,
        Guid? replaces = null)
    {
        using var part = new ByteArrayContent(file ?? Picture());
        part.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using var form = new MultipartFormDataContent();
        form.Add(part, "file", "me.jpg");
        if (replaces is { } old)
        {
            form.Add(new StringContent(old.ToString()), "replaces");
        }

        return await client.PostAsync(new Uri(OwnPhotos, UriKind.Relative), form);
    }

    /// <summary>Adds a photo that then waits, and returns its identifier.</summary>
    public static async Task<Guid> UploadedAsync(HttpClient client, Guid? replaces = null)
    {
        var before = Ids(await ListAsync(client));
        using var response = await UploadAsync(client, replaces: replaces);
        return Ids(Photos(await OkAsync(response))).Except(before).Single();
    }

    public static async Task<JsonArray> ListAsync(HttpClient client)
    {
        using var response = await DiscoveryProfileApi.GetAsync(client, OwnPhotos);
        return Photos(await OkAsync(response));
    }

    public static Task<HttpResponseMessage> OrderAsync(HttpClient client, params Guid[] photoIds) =>
        client.PutAsJsonAsync(new Uri(OwnPhotos + "/order", UriKind.Relative), new { photoIds });

    public static Task<HttpResponseMessage> TakeAwayAsync(HttpClient client, Guid photoId) =>
        client.DeleteAsync(new Uri($"{OwnPhotos}/{photoId}", UriKind.Relative));

    public static JsonArray Photos(JsonObject answer) => answer["photos"]!.AsArray();

    public static Guid[] Ids(JsonArray photos) => [.. photos.Select(photo => photo!["id"]!.GetValue<Guid>())];

    /// <summary>The photos as "state" or "state main", in order.</summary>
    public static string[] States(JsonArray photos) => [.. photos.Select(photo =>
        photo!["state"]!.GetValue<string>() + (photo["isMain"]!.GetValue<bool>() ? " main" : ""))];

    /// <summary>Gives a person an approved photo, as an upload and its check do.</summary>
    public static async Task<Guid> ApprovedAsync(Guid userId, bool showsFace = true)
    {
        var id = Guid.CreateVersion7();
        await StaffApi.OwnerAsync("""
            INSERT INTO wecan.media_files (id, owner_id, purpose, storage_key, state, position, shows_face,
                                           uploaded_at, decided_at)
            SELECT $1, $2, 1, replace($1::text, '-', ''), 2,
                   (SELECT min(place) FROM generate_series(1, 4) place
                    WHERE NOT EXISTS (SELECT FROM wecan.media_files WHERE owner_id = $2 AND position = place)),
                   $3, now(), now()
            """, id, userId, showsFace);
        return id;
    }

    /// <summary>The state of a photo as "state position", with 0 for no position.</summary>
    public static Task<string> StoredAsync(Guid photoId) => StaffApi.OwnerScalarAsync<string>(
        "SELECT state || ' ' || coalesce(position, 0) FROM wecan.media_files WHERE id = $1", photoId);
}

/// <summary>A storage that keeps its files in memory.</summary>
internal sealed class PhotoShelf : IPhotoStorage
{
    public ConcurrentDictionary<string, ProcessedPhoto> Files { get; } = new(StringComparer.Ordinal);

    public bool IsAvailable { get; set; } = true;

    /// <summary>Whether it takes and deletes files, as a storage that is out of order does not.</summary>
    public bool Works { get; set; } = true;

    public Task<bool> SaveAsync(string storageKey, ProcessedPhoto photo, CancellationToken cancellationToken) =>
        Task.FromResult(Works && Files.TryAdd(storageKey, photo));

    public Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        if (Works)
        {
            Files.TryRemove(storageKey, out _);
        }

        return Task.FromResult(Works);
    }

    public PhotoLinks Links(string storageKey) => new(new Uri($"https://photos.wecan.test/{storageKey}/small"),
        new Uri($"https://photos.wecan.test/{storageKey}/large"),
        new DateTimeOffset(2027, 1, 1, 11, 0, 0, TimeSpan.Zero));
}
