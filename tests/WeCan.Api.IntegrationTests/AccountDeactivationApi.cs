using System.Net;
using System.Text.Json.Nodes;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that deactivate an account and answer the reactivation choice on the sign-in page.</summary>
internal static class AccountDeactivationApi
{
    public const string Route = "/api/v1/account/deactivation";

    /// <summary>The scope the app asks for on its "Deactivate account" screen.</summary>
    public const string Scope = "profile:read account:deactivate offline_access";

    /// <summary>Signs in with the password, asking for the given scope, and returns the token response.</summary>
    public static Task<JsonObject> TokensAsync(HttpClient browser, string login, string scope = Scope) =>
        AccountDeletionApi.TokensAsync(browser, login, scope);

    /// <summary>Asks for the deactivation of the caller's account.</summary>
    public static Task<HttpResponseMessage> DeactivateAsync(HttpClient client) =>
        client.PostAsync(new Uri(Route, UriKind.Relative), content: null);

    /// <summary>Signs in with the password and deactivates the account, which must be accepted.</summary>
    public static async Task DeactivatedAsync(RegistrationApi api, string login)
    {
        using var browser = TokenServerHost.Client(api.Host);
        using var client = AccountDeletionApi.Client(api, await TokensAsync(browser, login));
        using var response = await DeactivateAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>The hidden fields of the "This account is deactivated" page, which must be the answer.</summary>
    public static async Task<List<KeyValuePair<string, string>>> ChoiceAsync(HttpResponseMessage page)
    {
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("This account is deactivated", html, StringComparison.Ordinal);
        Assert.Contains("value=\"reactivate\"", html, StringComparison.Ordinal);
        var fields = SignInApi.HiddenFields(html);
        Assert.Contains(fields, field => field.Key == "reactivation");
        return fields;
    }
}
