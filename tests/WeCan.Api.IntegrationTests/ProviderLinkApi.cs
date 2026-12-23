using System.Net;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Drives linking a Google identity to an existing password account through the sign-in page: the Google sign-in
/// that finds the address in use, the offer cookie, and the password that accepts it.
/// </summary>
internal static class ProviderLinkApi
{
    public const string OfferCookie = "__Host-wecan-link";

    /// <summary>Creates a password account and returns its address, as typed, and identifier.</summary>
    public static async Task<(string Email, Guid UserId)> PasswordAccountAsync(GoogleSignInApi api)
    {
        using var owner = api.Registration.Host.CreateClient();
        var email = RegistrationApi.NewAddress();
        var username = RegistrationCompletionApi.NewUsername();
        await RegistrationCompletionApi.ReadyAsync(api.Registration, owner, username, email);
        using var created = await RegistrationCompletionApi.CompleteAsync(owner);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (email, await api.Registration.ScalarAsync<Guid>("SELECT id FROM wecan.users WHERE username = $1",
            username));
    }

    /// <summary>
    /// Signs in with Google as <paramref name="person"/>, whose address an account has, and returns the page that
    /// offers the link. The browser then holds the offer cookie.
    /// </summary>
    public static async Task<string> OfferAsync(GoogleSignInApi api, HttpClient browser, FakeGoogle.Person person,
        params (string Name, string? Value)[] changes)
    {
        using var page = await api.SignInAsync(browser, person, changes);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains(page.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith(OfferCookie + "=", StringComparison.Ordinal)
            && value.Contains("httponly", StringComparison.OrdinalIgnoreCase)
            && value.Contains("secure", StringComparison.OrdinalIgnoreCase)
            && value.Contains("samesite=lax", StringComparison.OrdinalIgnoreCase));
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("To link Google to it, sign in to it now", html, StringComparison.Ordinal);
        return html;
    }

    /// <summary>The hidden fields of the page's password form, which comes before the provider form.</summary>
    public static List<KeyValuePair<string, string>> PasswordForm(string html)
    {
        var end = html.IndexOf("<p class=\"divider\">", StringComparison.Ordinal);
        return SignInApi.HiddenFields(end > 0 ? html[..end] : html);
    }

    /// <summary>Posts the password form of <paramref name="html"/> with the given login and password.</summary>
    public static Task<HttpResponseMessage> PasswordAsync(HttpClient browser, string html, string login,
        string password = RegistrationCompletionApi.StrongPassword) =>
        SignInApi.SubmitAsync(browser, PasswordForm(html), login, password);

    /// <summary>Whether a response removes the offer cookie.</summary>
    public static bool RemovesOffer(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
        && cookies.Any(value => value.StartsWith(OfferCookie + "=;", StringComparison.Ordinal));

    public const string Route = "/api/v1/account/sign-in-methods";

    /// <summary>
    /// Signs in with the password, asking for <c>sign-in-methods:manage</c> as the app's settings screen does, and
    /// returns a client that sends the access token.
    /// </summary>
    public static async Task<HttpClient> ManagerAsync(GoogleSignInApi api, string email,
        string scope = "profile:read sign-in-methods:manage offline_access")
    {
        using var browser = api.Browser();
        using var page = await browser.GetAsync(TokenServerHost.AuthorizeUri(("scope", scope)));
        using var signedIn = await PasswordAsync(browser, await page.Content.ReadAsStringAsync(), email);
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var token = (await RegistrationApi.ReadObjectAsync(redeemed))["access_token"]!.GetValue<string>();
        var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            token);
        return client;
    }

    /// <summary>Signs in with Google, asking for the scope, and returns a client that sends the access token.</summary>
    public static async Task<HttpClient> GoogleManagerAsync(GoogleSignInApi api, FakeGoogle.Person person,
        string scope = "profile:read sign-in-methods:manage offline_access")
    {
        using var browser = api.Browser();
        using var signedIn = await api.SignInAsync(browser, person, ("scope", scope));
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            (await RegistrationApi.ReadObjectAsync(redeemed))["access_token"]!.GetValue<string>());
        return client;
    }

    /// <summary>Creates a password account with Google linked through the sign-in page.</summary>
    public static async Task<(string Email, Guid UserId, FakeGoogle.Person Person)> LinkedAccountAsync(
        GoogleSignInApi api)
    {
        var (email, userId) = await PasswordAccountAsync(api);
        var person = new FakeGoogle.Person("google-" + Guid.NewGuid().ToString("N"), email.ToLowerInvariant());
        using var browser = api.Browser();
        using var linked = await PasswordAsync(browser, await OfferAsync(api, browser, person), email);
        Assert.True(SignInApi.ReturnParameters(linked).ContainsKey("code"));
        return (email, userId, person);
    }

    /// <summary>The stable code of a problem details answer.</summary>
    public static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await RegistrationApi.ReadObjectAsync(response))["code"]?.GetValue<string>();
}
