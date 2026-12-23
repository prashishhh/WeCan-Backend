using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls to the device management routes with a device's own access token.</summary>
internal static class SessionsApi
{
    public const string Route = "/api/v1/sessions";

    /// <summary>An API client that presents the access token from a token response.</summary>
    public static HttpClient Device(SignInApi api, JsonObject tokens)
    {
        var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens["access_token"]!.GetValue<string>());
        return client;
    }

    public static Task<HttpResponseMessage> ListAsync(HttpClient client) =>
        client.GetAsync(new Uri(Route, UriKind.Relative));

    public static Task<HttpResponseMessage> SignOutAsync(HttpClient client, string target) =>
        client.DeleteAsync(new Uri($"{Route}/{target}", UriKind.Relative));

    public static Task<HttpResponseMessage> ProfileAsync(HttpClient client) =>
        client.GetAsync(new Uri("/api/v1/users/me", UriKind.Relative));

    /// <summary>The session named in a token response's access token.</summary>
    public static Guid Session(JsonObject tokens) =>
        Guid.Parse(SignInApi.Segment(tokens["access_token"]!.GetValue<string>(), 1)["sid"]!.GetValue<string>());

    /// <summary>Asserts a 401 with a Bearer challenge and no private data.</summary>
    public static async Task AssertUnauthenticatedAsync(HttpResponseMessage response)
    {
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.Contains(response.Headers.WwwAuthenticate, entry => entry.Scheme == "Bearer");
        Assert.DoesNotContain("sessions\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
