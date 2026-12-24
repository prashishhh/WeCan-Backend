using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that block, unblock and report people.</summary>
internal static class SafetyApi
{
    public const string Blocks = "/api/v1/blocks";
    public const string Reports = "/api/v1/reports";

    public static Task<HttpResponseMessage> BlockAsync(HttpClient client, Guid userId) =>
        client.PutAsync(new Uri($"{Blocks}/{userId}", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> UnblockAsync(HttpClient client, Guid userId) =>
        client.DeleteAsync(new Uri($"{Blocks}/{userId}", UriKind.Relative));

    public static Task<HttpResponseMessage> ListAsync(HttpClient client, string query = "") =>
        client.GetAsync(new Uri(Blocks + query, UriKind.Relative));

    /// <summary>Reports a profile. Null for a member leaves it out.</summary>
    public static Task<HttpResponseMessage> ReportAsync(HttpClient client, Guid targetId, string reason = "harassment",
        string? note = null, string targetType = "profile")
    {
        var body = new JsonObject { ["targetType"] = targetType, ["targetId"] = targetId, ["reason"] = reason };
        if (note is not null)
        {
            body["note"] = note;
        }

        return client.PostAsJsonAsync(new Uri(Reports, UriKind.Relative), body);
    }

    /// <summary>Asserts that a change was made, which answers without a body.</summary>
    public static async Task DoneAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>The identifier of an accepted report.</summary>
    public static async Task<Guid> ReportIdAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await RegistrationApi.ReadObjectAsync(response))["reportId"]!.GetValue<Guid>();
    }

    /// <summary>Whether the first account blocks the second.</summary>
    public static async Task<bool> IsBlockedAsync(RegistrationApi api, Guid blocker, Guid blocked) =>
        await api.CountAsync("SELECT count(*) FROM wecan.blocks WHERE blocker_id = $1 AND blocked_id = $2", blocker,
            blocked) == 1;

    /// <summary>
    /// The answer of one of the shared visibility rules. The owner asks, because no role may call them until a feature
    /// needs them.
    /// </summary>
    public static async Task<bool> RuleAsync(string rule, Guid viewer, Guid target)
    {
        await using var owner = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!);
        await using var command = owner.CreateCommand($"SELECT wecan.{rule}($1, $2)");
        command.Parameters.AddWithValue(viewer);
        command.Parameters.AddWithValue(target);
        return (bool)(await command.ExecuteScalarAsync())!;
    }
}
