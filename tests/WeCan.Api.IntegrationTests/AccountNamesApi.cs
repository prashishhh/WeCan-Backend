using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that read and change the caller's display name and username.</summary>
internal static class AccountNamesApi
{
    public const string Route = "/api/v1/account/names";

    /// <summary>The scope the app asks for on its "Edit profile" screen.</summary>
    public const string Scope = "profile:read profile:edit offline_access";

    /// <summary>Registers an account, signs in with <see cref="Scope"/> and returns a client for it.</summary>
    public static async Task<(HttpClient Client, string Email, Guid UserId)> SignedInAsync(SignInApi api,
        string scope = Scope)
    {
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var client = AccountDeletionApi.Client(api.Registration,
            await AccountDeletionApi.TokensAsync(browser, email, scope));
        return (client, email, userId);
    }

    /// <summary>
    /// Signs the account in again and returns a fresh client, as the app does after its 15-minute access token expires.
    /// </summary>
    public static async Task<HttpClient> ClientAsync(SignInApi api, string email, string scope = Scope)
    {
        using var browser = api.Browser();
        return AccountDeletionApi.Client(api.Registration, await AccountDeletionApi.TokensAsync(browser, email, scope));
    }

    /// <summary>Whether a new sign-up may save the name on its draft.</summary>
    public static async Task<HttpStatusCode> SignUpChoosesAsync(RegistrationApi api, string username)
    {
        using var signUp = api.Host.CreateClient();
        await RegistrationProfileApi.AuthenticateAsync(api, signUp);
        using var details = await RegistrationProfileApi.PutAsync(signUp, RegistrationProfileApi.Details,
            RegistrationCompletionApi.AdultDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var chosen = await RegistrationProfileApi.PutAsync(signUp, RegistrationProfileApi.Selection,
            new JsonObject { ["username"] = username }.ToJsonString());
        return chosen.StatusCode;
    }

    public static Task<HttpResponseMessage> ReadAsync(HttpClient client) =>
        client.GetAsync(new Uri(Route, UriKind.Relative));

    public static Task<HttpResponseMessage> DisplayNameAsync(HttpClient client, string displayName) =>
        client.PutAsJsonAsync(new Uri(Route + "/display-name", UriKind.Relative), new { displayName });

    public static Task<HttpResponseMessage> UsernameAsync(HttpClient client, string username) =>
        client.PutAsJsonAsync(new Uri(Route + "/username", UriKind.Relative), new { username });

    /// <summary>The current username of an account.</summary>
    public static Task<string> CurrentUsernameAsync(RegistrationApi api, Guid userId) =>
        api.ScalarAsync<string>("SELECT username FROM wecan.users WHERE id = $1", userId);

    /// <summary>Asserts a 409 change_too_soon that names the given time.</summary>
    public static async Task AssertTooSoonAsync(HttpResponseMessage response, DateTimeOffset nextChangeAt)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal("change_too_soon", problem["code"]!.GetValue<string>());
        Assert.Equal(nextChangeAt, problem["nextChangeAt"]!.GetValue<DateTimeOffset>());
    }

    /// <summary>The JSON answer of a successful call.</summary>
    public static async Task<JsonObject> OkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await RegistrationApi.ReadObjectAsync(response);
    }
}
