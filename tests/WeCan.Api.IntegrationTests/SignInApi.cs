using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Media.Storage;
using WeCan.Infrastructure.Identity.Tokens;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Drives the sign-in page as the app's system browser would: opens the authorization request, reads the form,
/// posts it back and redeems the code at the token endpoint. Accounts are created through real registration.
/// </summary>
internal sealed partial class SignInApi : IAsyncDisposable
{
    public const string AuthorizePath = "/connect/authorize";

    public SignInApi(IPAddress? clientAddress = null, Action<IServiceCollection>? services = null)
    {
        Registration = new RegistrationApi(clientAddress, more =>
            {
                more.AddSingleton<IPhotoStorage>(Photos);
                services?.Invoke(more);
            },
            [.. TokenServerHost.Settings().Select(setting => (setting.Key, setting.Value))]);
    }

    /// <summary>The API with the token server on, a recording email sender and a controllable clock.</summary>
    public RegistrationApi Registration { get; }

    /// <summary>The files of the photos that were added.</summary>
    public PhotoShelf Photos { get; } = new();

    /// <summary>A browser: HTTPS on the issuer's host, keeping cookies and never following redirects.</summary>
    public HttpClient Browser() => TokenServerHost.Client(Registration.Host);

    public ValueTask DisposeAsync() => Registration.DisposeAsync();

    /// <summary>Registers an account with <see cref="StrongPassword"/> and returns its address and identifier.</summary>
    public async Task<(string Email, Guid UserId)> RegisterAsync()
    {
        using var client = Registration.Host.CreateClient();
        var email = RegistrationApi.NewAddress();
        var username = NewUsername();
        await ReadyAsync(Registration, client, username, email);
        using var created = await CompleteAsync(client);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (email, await Registration.ScalarAsync<Guid>("SELECT id FROM wecan.users WHERE username = $1", username));
    }

    /// <summary>
    /// Registers an account by phone with <see cref="StrongPassword"/> and returns its E.164 number and identifier.
    /// </summary>
    public async Task<(string Phone, Guid UserId)> RegisterByPhoneAsync()
    {
        using var client = Registration.Host.CreateClient();
        var phone = RegistrationApi.NewPhone();
        var username = NewUsername();
        await RegistrationProfileApi.AuthenticateByPhoneAsync(Registration, client, phone);
        using var details = await RegistrationProfileApi.PutAsync(client, RegistrationProfileApi.Details, AdultDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var selection = await RegistrationProfileApi.PutAsync(client, RegistrationProfileApi.Selection,
            new JsonObject { ["username"] = username }.ToJsonString());
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        using var consents = await RegistrationProfileApi.PutAsync(client, Consents,
            RequiredDecisions(await DocumentsAsync(client)));
        Assert.Equal(HttpStatusCode.OK, consents.StatusCode);
        using var created = await CompleteAsync(client);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (phone, await Registration.ScalarAsync<Guid>("SELECT id FROM wecan.users WHERE username = $1", username));
    }

    /// <summary>Opens the sign-in page and returns its hidden fields, anti-forgery token included.</summary>
    public static async Task<List<KeyValuePair<string, string>>> OpenAsync(HttpClient browser,
        params (string Name, string? Value)[] changes)
    {
        using var page = await browser.GetAsync(TokenServerHost.AuthorizeUri(changes));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        return HiddenFields(await page.Content.ReadAsStringAsync());
    }

    /// <summary>Posts the form with the given hidden fields, email address or phone number, and password.</summary>
    public static Task<HttpResponseMessage> SubmitAsync(HttpClient browser,
        IEnumerable<KeyValuePair<string, string>> hidden, string? login, string? password)
    {
        var fields = hidden.ToList();
        if (login is not null)
        {
            fields.Add(new("login", login));
        }

        if (password is not null)
        {
            fields.Add(new("password", password));
        }

        return browser.PostAsync(new Uri(AuthorizePath, UriKind.Relative), new FormUrlEncodedContent(fields));
    }

    /// <summary>Posts exactly the given fields to the sign-in page.</summary>
    public static Task<HttpResponseMessage> PostAsync(HttpClient browser, IEnumerable<KeyValuePair<string, string>> fields) =>
        browser.PostAsync(new Uri(AuthorizePath, UriKind.Relative), new FormUrlEncodedContent(fields));

    /// <summary>The session choices on a device-limit page, in the order shown.</summary>
    public static List<Guid> DeviceChoices(string html) =>
        DeviceOption().Matches(html).Select(match => Guid.Parse(match.Groups[1].Value)).ToList();

    /// <summary>Signs in and redeems the code, returning the token response.</summary>
    public static async Task<JsonObject> TokensAsync(HttpClient browser, string email, string password = StrongPassword)
    {
        using var response = await SignInAsync(browser, email, password);
        using var redeemed = await RedeemAsync(browser, ReturnParameters(response)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        return JsonNode.Parse(await redeemed.Content.ReadAsStringAsync())!.AsObject();
    }

    /// <summary>
    /// Signs in as the app does when it also manages devices, with the <c>sessions:manage</c> scope, and returns the
    /// token response.
    /// </summary>
    public static async Task<JsonObject> ManagerTokensAsync(HttpClient browser, string email)
    {
        var hidden = await OpenAsync(browser, ("scope", "profile:read sessions:manage offline_access"));
        using var response = await SubmitAsync(browser, hidden, email, StrongPassword);
        using var redeemed = await RedeemAsync(browser, ReturnParameters(response)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        return JsonNode.Parse(await redeemed.Content.ReadAsStringAsync())!.AsObject();
    }

    /// <summary>Opens the page and signs in, returning the response to the post.</summary>
    public static async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string email,
        string password = StrongPassword) => await SubmitAsync(browser, await OpenAsync(browser), email, password);

    /// <summary>Redeems a code as the app does, with the PKCE verifier.</summary>
    public static Task<HttpResponseMessage> RedeemAsync(HttpClient client, string code,
        string verifier = TokenServerHost.Verifier) =>
        client.PostAsync(new Uri("/connect/token", UriKind.Relative), new FormUrlEncodedContent([
            new("grant_type", "authorization_code"), new("client_id", TokenServerSettings.AppClientId),
            new("redirect_uri", TokenServerHost.Redirect), new("code", code), new("code_verifier", verifier)
        ]));

    public static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken) =>
        client.PostAsync(new Uri("/connect/token", UriKind.Relative), new FormUrlEncodedContent([
            new("grant_type", "refresh_token"), new("client_id", TokenServerSettings.AppClientId),
            new("refresh_token", refreshToken)
        ]));

    /// <summary>The query parameters of the address the browser is sent back to.</summary>
    public static Dictionary<string, string> ReturnParameters(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith(TokenServerHost.Redirect + "?", location, StringComparison.Ordinal);
        return location[(TokenServerHost.Redirect.Length + 1)..].Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => Uri.UnescapeDataString(pair[1]));
    }

    /// <summary>Decodes a JWT segment without checking it, to read the header or claims.</summary>
    public static JsonObject Segment(string jwt, int index)
    {
        var part = jwt.Split('.')[index].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + ((4 - (part.Length % 4)) % 4), '=');
        return JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(part)))!.AsObject();
    }

    public static List<KeyValuePair<string, string>> HiddenFields(string html) =>
        HiddenInput().Matches(html).Select(match => KeyValuePair.Create(
            WebUtility.HtmlDecode(match.Groups[1].Value), WebUtility.HtmlDecode(match.Groups[2].Value))).ToList();

    /// <summary>The page with its per-request anti-forgery token removed, for comparing two answers.</summary>
    public static string WithoutToken(string html) => HiddenInput().Replace(html, match =>
        match.Groups[1].Value == "__RequestVerificationToken" ? string.Empty : match.Value);

    [GeneratedRegex("<input type=\"radio\" name=\"session\" value=\"([0-9a-f-]{36})\"")]
    private static partial Regex DeviceOption();

    [GeneratedRegex("<input type=\"hidden\" name=\"([^\"]*)\" value=\"([^\"]*)\">")]
    private static partial Regex HiddenInput();
}
