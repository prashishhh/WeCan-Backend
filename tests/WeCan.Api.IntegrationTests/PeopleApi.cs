using System.Text.Json.Nodes;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that browse people and open a profile.</summary>
internal static class PeopleApi
{
    public const string People = "/api/v1/people";

    /// <summary>A visible person with some answers of their own.</summary>
    public static async Task<Member> PersonAsync(ConnectionsApi people, params (string Name, JsonNode? Value)[] answers)
    {
        var member = await people.VisibleAsync();
        await ChangeAsync(member, answers);
        return member;
    }

    public static async Task ChangeAsync(Member member, params (string Name, JsonNode? Value)[] answers)
    {
        using var saved = await DiscoveryProfileApi.SaveAsync(member.Client, DiscoveryProfileApi.Answers(answers));
        await AccountNamesApi.OkAsync(saved);
    }

    public static Task<HttpResponseMessage> BrowseAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, People + query);

    public static async Task<Guid[]> FoundAsync(HttpClient client, string query) =>
        [.. (await ItemsAsync(BrowseAsync(client, query))).Select(item => item!["userId"]!.GetValue<Guid>())];

    public static Task<HttpResponseMessage> OpenAsync(HttpClient client, Guid userId) =>
        DiscoveryProfileApi.GetAsync(client, $"{People}/{userId}");

    public static async Task<JsonObject> ProfileAsync(HttpClient client, Guid userId)
    {
        using var response = await OpenAsync(client, userId);
        return await AccountNamesApi.OkAsync(response);
    }
}
