using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that read the screens which bring all of Discovery together.</summary>
internal static class DiscoveryApi
{
    public const string Home = "/api/v1/discovery/home";
    public const string Search = "/api/v1/discovery/search";
    public const string Mine = "/api/v1/discovery/mine";
    public const string PlanAllowance = "/api/v1/discovery/plan-allowance";

    /// <summary>The API with every feature switched on, and people who may also chat.</summary>
    public static ConnectionsApi People()
    {
        var people = OpportunitiesApi.People();
        people.Switches.On.UnionWith(Enum.GetValues<DiscoveryFeature>());
        return people;
    }

    public static Task<HttpResponseMessage> HomeAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, Home + query);

    /// <summary>The first screen of a person, which must open.</summary>
    public static async Task<JsonObject> OpenedHomeAsync(HttpClient client, string query = "")
    {
        using var response = await HomeAsync(client, query);
        return await AccountNamesApi.OkAsync(response);
    }

    public static Task<HttpResponseMessage> SearchAsync(HttpClient client, string text, string more = "") =>
        DiscoveryProfileApi.GetAsync(client, $"{Search}?q={Uri.EscapeDataString(text)}{more}");

    /// <summary>What a search finds, which must be allowed.</summary>
    public static async Task<JsonObject> FoundAsync(HttpClient client, string text, string more = "")
    {
        using var response = await SearchAsync(client, text, more);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>The identifiers of one list of cards.</summary>
    public static Guid[] Ids(JsonObject lists, string list, string id) =>
        [.. lists[list]!.AsArray().Select(card => card![id]!.GetValue<Guid>())];

    public static Task<HttpResponseMessage> MineAsync(HttpClient client, string query) =>
        DiscoveryProfileApi.GetAsync(client, Mine + query);

    public static Task<HttpResponseMessage> AllowanceAsync(HttpClient client) =>
        DiscoveryProfileApi.GetAsync(client, PlanAllowance);

    /// <summary>What a person can still plan, which must be readable.</summary>
    public static async Task<JsonObject> AllowedAsync(HttpClient client)
    {
        using var response = await AllowanceAsync(client);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>One list of My Discovery.</summary>
    public static Task<JsonArray> ItemsAsync(HttpClient client, string type, string more = "") =>
        ConnectionsApi.ItemsAsync(MineAsync(client, $"?type={type}{more}"));

    /// <summary>One list of My Discovery, each item as "title: status, mine, waiting".</summary>
    public static async Task<string[]> LinesAsync(HttpClient client, string type, string more = "") =>
        [.. (await ItemsAsync(client, type, more)).Select(item =>
            $"{item!["title"]}: {item["status"]}, {item["mine"]}, {item["waiting"]?.ToString() ?? "-"}")];
}
