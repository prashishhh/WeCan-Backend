using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that write, read and delete the posts and replies of a community.</summary>
internal static class CommunityPostsApi
{
    public const string Text = "Who brings the tea?";

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid id, string text = Text,
        Guid? clientId = null) => client.PostAsJsonAsync(new Uri($"{Communities}/{id}/posts", UriKind.Relative),
            new { clientPostId = clientId ?? Guid.NewGuid(), text });

    public static Task<HttpResponseMessage> ReplyAsync(HttpClient client, Guid postId, string text = "I do.",
        Guid? clientId = null) => client.PostAsJsonAsync(
            new Uri($"{Communities}/posts/{postId}/replies", UriKind.Relative),
            new { clientReplyId = clientId ?? Guid.NewGuid(), text });

    /// <summary>The identifier of a post or reply that was saved.</summary>
    public static async Task<Guid> SavedAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The text answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return Assert.Single(await RegistrationApi.ReadObjectAsync(response)).Value!.GetValue<Guid>();
    }

    public static Task<HttpResponseMessage> PostsAsync(HttpClient client, Guid id, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, $"{Communities}/{id}/posts{query}");

    public static Task<HttpResponseMessage> RepliesAsync(HttpClient client, Guid postId, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, $"{Communities}/posts/{postId}/replies{query}");

    public static Task<HttpResponseMessage> PostOfAsync(HttpClient client, Guid postId) =>
        DiscoveryProfileApi.GetAsync(client, $"{Communities}/posts/{postId}");

    /// <summary>A post that the person can read.</summary>
    public static async Task<JsonObject> ReadAsync(HttpClient client, Guid postId)
    {
        using var response = await PostOfAsync(client, postId);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>The posts that a person reads in a community.</summary>
    public static async Task<Guid[]> ReadPostsAsync(HttpClient client, Guid id, string query = "") =>
        [.. (await ItemsAsync(PostsAsync(client, id, query))).Select(item => item!["postId"]!.GetValue<Guid>())];

    /// <summary>The texts of the replies that a person reads, null for a deleted one.</summary>
    public static async Task<IReadOnlyList<string?>> ReadRepliesAsync(HttpClient client, Guid postId) =>
        [.. (await ItemsAsync(RepliesAsync(client, postId))).Select(item => item!["text"]?.GetValue<string>())];

    public static Task<HttpResponseMessage> DeletePostAsync(HttpClient client, Guid postId) =>
        client.DeleteAsync(new Uri($"{Communities}/posts/{postId}", UriKind.Relative));

    public static Task<HttpResponseMessage> DeleteReplyAsync(HttpClient client, Guid replyId) =>
        client.DeleteAsync(new Uri($"{Communities}/replies/{replyId}", UriKind.Relative));

    public static Task<HttpResponseMessage> MarkReadAsync(HttpClient client, Guid id, Guid postId) =>
        client.PutAsJsonAsync(new Uri($"{Communities}/{id}/read", UriKind.Relative), new { postId });

    /// <summary>
    /// Asserts who may delete the text of somebody else: nobody who cannot read it, and no member without a role. A
    /// moderator may.
    /// </summary>
    public static async Task AssertDeletedByModeratorsAsync(ConnectionsApi people,
        Func<Member, Guid, Task<Guid>> write, Func<HttpClient, Guid, Task<HttpResponseMessage>> delete)
    {
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"));
        await JoinedAsync(bikash.Client, id);
        var text = await write(asha, id);
        await NotFoundAsync(delete(chandra.Client, text));
        await NotFoundAsync(delete(bikash.Client, Guid.NewGuid()));
        await JoinedAsync(chandra.Client, id);
        await RoleRequiredAsync(delete(chandra.Client, text));
        await SafetyApi.DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "moderator"));
        await SafetyApi.DoneAsync(delete(bikash.Client, text));
    }
}
