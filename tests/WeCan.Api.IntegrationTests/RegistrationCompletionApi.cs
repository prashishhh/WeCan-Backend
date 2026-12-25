using System.Net;
using System.Text.Json.Nodes;
using Npgsql;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Serializes test classes that read or publish registration documents, so a temporary publication never changes
/// the documents another test expects.
/// </summary>
[CollectionDefinition(Name)]
public sealed class RegistrationDocuments
{
    public const string Name = "Registration documents";
}

/// <summary>Drives a draft through every step before account creation, with synthetic data.</summary>
internal static class RegistrationCompletionApi
{
    public const string Consents = "/api/v1/registration/consents";
    public const string Complete = "/api/v1/registration/complete";
    public const string StrongPassword = "correct horse battery staple";

    // Old enough by both the test clock and the database clock, which the account trigger uses.
    public const string AdultDetails = """{"fullName":"Asha Synthetic","displayName":"Asha","dateOfBirth":"1990-05-17"}""";

    /// <summary>The documents the draft is offered, keyed by type, as a client reads them from progress.</summary>
    public static async Task<Dictionary<string, (Guid Id, string Version)>> DocumentsAsync(HttpClient client)
    {
        using var response = await ProgressAsync(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadObjectAsync(response))["documents"]!.AsArray().ToDictionary(
            node => node!["documentType"]!.GetValue<string>(),
            node => (node!["documentId"]!.GetValue<Guid>(), node["version"]!.GetValue<string>()));
    }

    public static string Decisions(params (Guid Id, string Version, string Action)[] decisions) =>
        new JsonObject
        {
            ["decisions"] = new JsonArray(decisions.Select(decision => (JsonNode)new JsonObject
            {
                ["documentId"] = decision.Id,
                ["version"] = decision.Version,
                ["action"] = decision.Action
            }).ToArray())
        }.ToJsonString();

    /// <summary>Terms accepted and privacy acknowledged, with an optional marketing decision.</summary>
    public static string RequiredDecisions(Dictionary<string, (Guid Id, string Version)> documents,
        string? marketing = null)
    {
        var decisions = new List<(Guid, string, string)>
        {
            (documents["terms"].Id, documents["terms"].Version, "accept"),
            (documents["privacy"].Id, documents["privacy"].Version, "acknowledge")
        };
        if (marketing is not null)
        {
            decisions.Add((documents["marketing"].Id, documents["marketing"].Version, marketing));
        }

        return Decisions([.. decisions]);
    }

    /// <summary>Verifies an address, saves adult details and a username, and leaves the draft before consents.</summary>
    public static async Task<Guid> BeforeConsentsAsync(RegistrationApi api, HttpClient client, string username,
        string? email = null)
    {
        var id = await AuthenticateAsync(api, client, email);
        using var details = await PutAsync(client, Details, AdultDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var selection = await PutAsync(client, Selection, new JsonObject { ["username"] = username }.ToJsonString());
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        return id;
    }

    /// <summary>Completes every step except account creation.</summary>
    public static async Task<Guid> ReadyAsync(RegistrationApi api, HttpClient client, string username,
        string? email = null, string? marketing = null)
    {
        var id = await BeforeConsentsAsync(api, client, username, email);
        using var saved = await PutAsync(client, Consents, RequiredDecisions(await DocumentsAsync(client), marketing));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        return id;
    }

    public static Task<HttpResponseMessage> CompleteAsync(HttpClient client, string password = StrongPassword) =>
        PostAsync(client, Complete, new JsonObject { ["password"] = password }.ToJsonString());

    // Letters from g to v only. Among random digits the name filter can read a protected word: "57aff" is "staff".
    public static string NewUsername() => "u" + string.Concat(Guid.NewGuid().ToString("N")[..20]
        .Select(digit => (char)('g' + Convert.ToInt32(digit.ToString(), 16))));

    /// <summary>
    /// Arranges documents as the owner role, because no application role may publish them. Never used by the API.
    /// </summary>
    public static async Task OwnerExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER"));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
