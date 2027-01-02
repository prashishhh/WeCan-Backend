using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Drives confirming who is using a signed-in device: the two calls of the app and the page between them.
/// </summary>
internal static class SessionConfirmationApi
{
    public const string Route = "/api/v1/sessions/current/confirmation";

    /// <summary>
    /// The scopes of a device that manages its session and makes every change that needs a recent sign-in.
    /// </summary>
    public const string Scope = "profile:read sessions:manage sign-in-methods:manage account:deactivate "
        + "account:delete offline_access";

    /// <summary>A PKCE pair of its own, so the code of the page matches nothing else.</summary>
    public const string Verifier = "confirmation-verifier-0123456789-abcdefghijklm";

    public static string Challenge { get; } = System.Buffers.Text.Base64Url.EncodeToString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(Verifier)));

    public static Task<HttpResponseMessage> StartAsync(HttpClient client) =>
        client.PostAsync(new Uri(Route, UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> CompleteAsync(HttpClient client, string code, string verifier = Verifier) =>
        client.PostAsJsonAsync(new Uri(Route + "/complete", UriKind.Relative),
            new { confirmationCode = code, codeVerifier = verifier });

    /// <summary>Starts a confirmation, which must succeed, and returns its value.</summary>
    public static async Task<string> StartedAsync(HttpClient client)
    {
        using var response = await StartAsync(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await RegistrationApi.ReadObjectAsync(response))["confirmation"]!.GetValue<string>();
    }

    /// <summary>The changes to the app's authorization request that open the page for a confirmation.</summary>
    public static (string Name, string? Value)[] Request(string confirmation,
        params (string Name, string? Value)[] more) =>
        [("session_confirmation", confirmation), ("code_challenge", Challenge), ("state", "state-2"), .. more];

    /// <summary>Opens the page and returns the hidden fields of its password form.</summary>
    public static async Task<List<KeyValuePair<string, string>>> OpenAsync(HttpClient browser, string confirmation)
    {
        using var page = await browser.GetAsync(TokenServerHost.AuthorizeUri(Request(confirmation)));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        AssertPage(html);
        return ProviderLinkApi.PasswordForm(html);
    }

    public static void AssertPage(string html)
    {
        Assert.Contains("<h1>Confirm it&#x27;s you</h1>", html, StringComparison.Ordinal);
        Assert.Contains("value=\"cancel\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("forgot-password", html, StringComparison.Ordinal);
    }

    /// <summary>Enters the password on the page and returns the code that reaches the app.</summary>
    public static async Task<string> ProveAsync(HttpClient browser, string confirmation, string login)
    {
        using var answer = await SignInApi.SubmitAsync(browser, await OpenAsync(browser, confirmation), login,
            StrongPassword);
        return Code(answer);
    }

    /// <summary>The code for the app in the page's redirect, which carries nothing that signs in.</summary>
    public static string Code(HttpResponseMessage answer)
    {
        var parameters = SignInApi.ReturnParameters(answer);
        Assert.Equal(["confirmation_code", "state"], parameters.Keys.Order());
        Assert.Equal("state-2", parameters["state"]);
        return parameters["confirmation_code"];
    }

    /// <summary>Asserts that the page sent the app an error instead of a code.</summary>
    public static void AssertReturnedError(HttpResponseMessage answer, string error)
    {
        var parameters = SignInApi.ReturnParameters(answer);
        Assert.Equal(error, parameters["error"]);
        Assert.Equal("state-2", parameters["state"]);
        Assert.DoesNotContain("confirmation_code", parameters.Keys);
        Assert.DoesNotContain("code", parameters.Keys);
    }

    public static async Task AssertInvalidAsync(HttpResponseMessage response)
    {
        using (response)
        {
            await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "confirmation_code_invalid");
        }
    }

    /// <summary>Signs in with every scope and returns the tokens.</summary>
    public static Task<JsonObject> TokensAsync(HttpClient browser, string login) =>
        AccountDeletionApi.TokensAsync(browser, login, Scope);

    public static Task<long> ConfirmedEventsAsync(RegistrationApi api, Guid userId) => api.CountAsync(
        "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2", userId,
        LoginEvents.SessionConfirmed);

    /// <summary>Moves past the time in which a sign-in counts as recent.</summary>
    public static void LetTheSignInAge(RegistrationApi api) =>
        api.Clock.Advance(SignInMethodRules.RecentSignIn + TimeSpan.FromSeconds(1));
}
