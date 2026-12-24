using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that fill in, show and hide the caller's Discovery profile.</summary>
internal static class DiscoveryProfileApi
{
    public const string Route = "/api/v1/discovery/profile";
    public const string Scope = "discovery:use offline_access";
    public const string Bio = "I enjoy trekking and good coffee.";

    /// <summary>
    /// The API as it will be once staff approve photos (step D6), so that appearing can be tested against the real
    /// database before then.
    /// </summary>
    /// <param name="more">Further stand-ins of a test.</param>
    public static SignInApi WithApprovedPhotos(Action<IServiceCollection>? more = null) => new(services: services =>
    {
        services.AddSingleton<IApprovedPhotos, ApprovedPhotos>();
        more?.Invoke(services);
    });

    private sealed class ApprovedPhotos : IApprovedPhotos
    {
        public Task<bool> AnyAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    /// <summary>Registers an account, signs in with the given scope and returns a client for it.</summary>
    public static Task<(HttpClient Client, string Email, Guid UserId)> SignedInAsync(SignInApi api,
        string scope = Scope) => AccountNamesApi.SignedInAsync(api, scope);

    /// <summary>A complete set of answers, with any of them replaced.</summary>
    public static JsonObject Answers(params (string Name, JsonNode? Value)[] changes)
    {
        var answers = new JsonObject
        {
            ["intents"] = new JsonArray("study", "friendship"),
            ["interests"] = new JsonArray("trekking", "coffee-and-tea"),
            ["areaCode"] = "np-kaski-pokhara",
            ["bio"] = Bio,
            ["languages"] = new JsonArray("nepali", "english"),
            ["showAge"] = true
        };
        foreach (var (name, value) in changes)
        {
            answers[name] = value;
        }

        return answers;
    }

    public static Task<HttpResponseMessage> ReadAsync(HttpClient client) => GetAsync(client, Route);

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, string route) =>
        client.GetAsync(new Uri(route, UriKind.Relative));

    public static Task<HttpResponseMessage> SaveAsync(HttpClient client, JsonObject answers) =>
        client.PutAsJsonAsync(new Uri(Route, UriKind.Relative), answers);

    public static Task<HttpResponseMessage> VisibilityAsync(HttpClient client, bool visible, Guid? document = null) =>
        client.PutAsJsonAsync(new Uri(Route + "/visibility", UriKind.Relative),
            new { visible, consentDocumentId = document });

    /// <summary>Saves complete answers and appears under the current document, which is returned.</summary>
    public static async Task<Guid> AppearAsync(HttpClient client)
    {
        using var saved = await SaveAsync(client, Answers());
        var document = (await AccountNamesApi.OkAsync(saved))["consentDocument"]!["documentId"]!.GetValue<Guid>();
        using var shown = await VisibilityAsync(client, visible: true, document);
        Assert.True((await AccountNamesApi.OkAsync(shown))["visible"]!.GetValue<bool>());
        return document;
    }

    /// <summary>Whether the stored profile is visible.</summary>
    public static async Task<bool> IsVisibleAsync(RegistrationApi api, Guid userId) => await api.CountAsync(
        "SELECT count(*) FROM wecan.discovery_profiles WHERE user_id = $1 AND visible_since IS NOT NULL", userId) == 1;

    /// <summary>How often the consent history holds the given decision about a discovery document.</summary>
    public static Task<long> ConsentsAsync(RegistrationApi api, Guid userId, short action) => api.CountAsync("""
        SELECT count(*) FROM wecan.user_consents c JOIN wecan.consent_documents d ON d.id = c.consent_document_id
        WHERE c.user_id = $1 AND c.action = $2 AND d.document_type = 'discovery'
        """, userId, action);

    /// <summary>The string values of a JSON array.</summary>
    public static string[] Strings(JsonNode? array) =>
        [.. array!.AsArray().Select(item => item!.GetValue<string>())];

    /// <summary>Asserts an error status with its stable code and returns the body.</summary>
    public static async Task<JsonObject> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status,
        string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal(code, problem["code"]!.GetValue<string>());
        return problem;
    }

    /// <summary>
    /// Asserts that a route refuses a caller without a token, without the scope, suspended or without a birth date.
    /// </summary>
    public static async Task AssertClosedAsync(SignInApi api, Func<HttpClient, Task<HttpResponseMessage>> call,
        string scope = Scope)
    {
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await call(anonymous);
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        var (reader, _, _) = await SignedInAsync(api, "profile:read offline_access");
        using (reader)
        {
            using var unscoped = await call(reader);
            Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
        }

        var (client, _, userId) = await SignedInAsync(api, scope);
        using (client)
        {
            await api.Registration.ExecuteAsync(
                "UPDATE wecan.user_profiles SET date_of_birth = NULL WHERE user_id = $1", userId);
            using var unknownAge = await call(client);
            await AssertProblemAsync(unknownAge, HttpStatusCode.Forbidden, "discovery_not_available");

            await api.Registration.ExecuteAsync(
                "UPDATE wecan.user_profiles SET date_of_birth = current_date - 6000 WHERE user_id = $1", userId);
            using var underage = await call(client);
            await AssertProblemAsync(underage, HttpStatusCode.Forbidden, "discovery_not_available");

            await api.Registration.ExecuteAsync(
                "UPDATE wecan.user_profiles SET date_of_birth = '1990-05-17' WHERE user_id = $1", userId);
            await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
            using var suspended = await call(client);
            await AssertProblemAsync(suspended, HttpStatusCode.Forbidden, "discovery_not_available");
        }
    }
}
