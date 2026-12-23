using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Exercises the production token scheme through real start and verify requests, with synthetic email.</summary>
internal static class RegistrationProfileApi
{
    public const string Progress = "/api/v1/registration/progress";
    public const string Details = "/api/v1/registration/personal-details";
    public const string Selection = "/api/v1/registration/username";
    public const string Availability = "/api/v1/registration/username-availability?username=";
    public const string Suggestions = "/api/v1/registration/username-suggestions";
    public const string ValidDetails = """{"fullName":" Éva Smith ","displayName":"नमस्ते 🌿","dateOfBirth":"2009-01-01"}""";

    public static async Task<Guid> AuthenticateAsync(RegistrationApi api, HttpClient client, string? email = null)
    {
        var (id, code) = await api.StartedAsync(client, email ?? NewAddress());
        using var response = await VerifyAsync(client, id, code);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await ReadObjectAsync(response))["registrationToken"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return id;
    }

    /// <summary>Starts and verifies a phone registration and authorizes the client with its token.</summary>
    public static async Task<Guid> AuthenticateByPhoneAsync(RegistrationApi api, HttpClient client, string phone)
    {
        using var started = await StartPhoneAsync(client, phone);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var id = Guid.Parse((await ReadObjectAsync(started))["registrationId"]!.GetValue<string>());
        using var response = await VerifyAsync(client, id, api.PhoneSender.LastCodeFor(phone));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await ReadObjectAsync(response))["registrationToken"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return id;
    }

    public static async Task<Guid> WithDetailsAsync(RegistrationApi api, HttpClient client)
    {
        var id = await AuthenticateAsync(api, client);
        using var saved = await PutAsync(client, Details, ValidDetails);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        return id;
    }

    public static async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, string json)
    {
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        return await client.PutAsync(new Uri(path, UriKind.Relative), body);
    }

    public static Task<HttpResponseMessage> CheckAsync(HttpClient client, string name) =>
        client.GetAsync(new Uri(Availability + Uri.EscapeDataString(name), UriKind.Relative));

    public static Task<HttpResponseMessage> ProgressAsync(HttpClient client) =>
        client.GetAsync(new Uri(Progress, UriKind.Relative));

    public static Task<HttpResponseMessage> SuggestAsync(HttpClient client) =>
        client.PostAsync(new Uri(Suggestions, UriKind.Relative), null);

    public static async Task AssertChallengeAsync(HttpResponseMessage response)
    {
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "verification_required");
        Assert.Contains(response.Headers.WwwAuthenticate, entry => entry.Scheme == "Bearer");
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
