using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ModerationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that give events and communities a cover, and read which ones they have.</summary>
internal static class CoversApi
{
    public static string EventCover(Guid id) => $"{EventsApi.Events}/{id}/cover";

    public static string CommunityCover(Guid id) => $"{CommunitiesApi.Communities}/{id}/cover";

    public static async Task<HttpResponseMessage> SetAsync(HttpClient client, string route, byte[]? file = null)
    {
        using var part = new ByteArrayContent(file ?? PhotosApi.Picture(800, 450));
        part.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using var form = new MultipartFormDataContent { { part, "file", "cover.jpg" } };
        return await client.PutAsync(new Uri(route, UriKind.Relative), form);
    }

    public static Task<HttpResponseMessage> RemoveAsync(HttpClient client, string route) =>
        client.DeleteAsync(new Uri(route, UriKind.Relative));

    /// <summary>Adds a cover, which must be accepted, and returns the picture that then waits.</summary>
    public static async Task<Guid> SentAsync(HttpClient client, string route)
    {
        await SafetyApi.DoneAsync(SetAsync(client, route));
        return await StaffApi.OwnerScalarAsync<Guid>(
            "SELECT id FROM wecan.media_files WHERE subject_id = $1 AND state = 1",
            Guid.Parse(route.Split('/')[^2]));
    }

    /// <summary>Approves a cover as staff do.</summary>
    public static Task ApproveAsync(StaffApi.Person staff, Guid photoId) =>
        DecidedAsync(staff.Client, $"{PhotosApi.Checks}/{photoId}/approval", new JsonObject { ["showsFace"] = false });

    /// <summary>Refuses a cover as staff do.</summary>
    public static Task RefuseAsync(StaffApi.Person staff, Guid photoId, string refusal = "unclear") =>
        DecidedAsync(staff.Client, $"{PhotosApi.Checks}/{photoId}/refusal", new JsonObject { ["refusal"] = refusal });

    /// <summary>
    /// The covers in an opened event or community: the shown one as "shown", and the other as its state and refusal.
    /// </summary>
    public static string[] Covers(JsonObject opened)
    {
        var found = new List<string>();
        if (opened["card"]!["cover"] is { } shown)
        {
            Assert.StartsWith("https://", shown["large"]!.GetValue<string>(), StringComparison.Ordinal);
            found.Add("shown");
        }

        if (opened["newCover"] is { } other)
        {
            Assert.StartsWith("https://", other["links"]!["small"]!.GetValue<string>(), StringComparison.Ordinal);
            found.Add($"{other["state"]} {other["refusal"]}".TrimEnd());
        }

        return [.. found];
    }

    /// <summary>The cover of the only item that a person saved, or null.</summary>
    public static async Task<JsonNode?> SavedCoverAsync(HttpClient client)
    {
        using var response = await SavedItemsApi.ListAsync(client);
        return Assert.Single((await AccountNamesApi.OkAsync(response))["items"]!.AsArray())!["cover"];
    }

    /// <summary>The address of the large size of the shown cover.</summary>
    public static string Address(JsonObject opened) => opened["card"]!["cover"]!["large"]!.GetValue<string>();
}
