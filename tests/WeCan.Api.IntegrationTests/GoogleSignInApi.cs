using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// The API with the token server and Google sign-in on, its calls to Google answered by <see cref="FakeGoogle"/>.
/// Drives the browser through the whole round trip: the sign-in page, the choice of Google, the person's approval
/// at Google, the callback and the return to the authorization request.
/// </summary>
internal sealed class GoogleSignInApi : IAsyncDisposable
{
    public const string CallbackPath = "/connect/callback/google";

    public GoogleSignInApi(params (string Key, string Value)[] overrides)
    {
        RegistrationApi? created = null;
        Google = new FakeGoogle(() => created!.Clock.GetUtcNow());
        created = new RegistrationApi(null,
            services => services.AddSingleton<IPostConfigureOptions<HttpClientFactoryOptions>>(
                new RouteToFake(Google.CreateHandler)),
            [.. TokenServerHost.Settings().Select(setting => (setting.Key, setting.Value)), .. FakeGoogle.Settings,
                .. overrides]);
        Registration = created;
    }

    public FakeGoogle Google { get; }

    public RegistrationApi Registration { get; }

    public HttpClient Browser() => TokenServerHost.Client(Registration.Host);

    public async ValueTask DisposeAsync()
    {
        await Registration.DisposeAsync();
        Google.Dispose();
    }

    /// <summary>A Google person who has never used WeCan.</summary>
    public static FakeGoogle.Person NewPerson(bool emailVerified = true) =>
        new(Guid.NewGuid().ToString("N")[..21], RegistrationApi.NewAddress("Google"), emailVerified);

    /// <summary>
    /// Opens the sign-in page, chooses Google and returns the address of Google's authorization request.
    /// </summary>
    public async Task<Uri> ChooseGoogleAsync(HttpClient browser, params (string Name, string? Value)[] changes)
    {
        using var page = await browser.GetAsync(TokenServerHost.AuthorizeUri(changes));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("Continue with Google", html, StringComparison.Ordinal);
        using var chosen = await SignInApi.PostAsync(browser, [.. GoogleForm(html), new("provider", "google")]);
        Assert.True(chosen.StatusCode == HttpStatusCode.Redirect, await chosen.Content.ReadAsStringAsync()
            + string.Join('\n', Google.Calls));
        return chosen.Headers.Location!;
    }

    /// <summary>The hidden fields of the page's Google form, which follows the password form.</summary>
    public static List<KeyValuePair<string, string>> GoogleForm(string html)
    {
        var start = html.IndexOf("<p class=\"divider\">", StringComparison.Ordinal);
        Assert.True(start > 0, "The page offers no Google sign-in.");
        return SignInApi.HiddenFields(html[start..]);
    }

    /// <summary>Returns from Google to the callback with the given query, and returns the callback's answer.</summary>
    public static Task<HttpResponseMessage> CallbackAsync(HttpClient browser, string query) =>
        browser.GetAsync(new Uri($"{CallbackPath}?{query}", UriKind.Relative));

    /// <summary>
    /// The whole round trip for <paramref name="person"/>: returns the answer of the authorization request that the
    /// browser is sent back to, after the callback.
    /// </summary>
    public async Task<HttpResponseMessage> SignInAsync(HttpClient browser, FakeGoogle.Person person,
        params (string Name, string? Value)[] changes)
    {
        using var callback = await ReturnFromGoogleAsync(browser, person, changes);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        var back = callback.Headers.Location!;
        Assert.StartsWith("/connect/authorize?", back.OriginalString, StringComparison.Ordinal);
        return await browser.GetAsync(back);
    }

    /// <summary>Chooses Google, approves at Google and returns the callback's answer.</summary>
    public async Task<HttpResponseMessage> ReturnFromGoogleAsync(HttpClient browser, FakeGoogle.Person person,
        params (string Name, string? Value)[] changes)
    {
        var request = await ChooseGoogleAsync(browser, changes);
        var code = Google.Approve(request, person);
        return await CallbackAsync(browser, $"code={Uri.EscapeDataString(code)}&state="
            + Uri.EscapeDataString(State(request)));
    }

    /// <summary>The state parameter of Google's authorization request.</summary>
    public static string State(Uri request) =>
        Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(request.Query)["state"].ToString();

    /// <summary>
    /// Signs up a new Google person through the browser and returns the redirect parameters that reach the app.
    /// </summary>
    public async Task<Dictionary<string, string>> HandoffAsync(HttpClient browser, FakeGoogle.Person person)
    {
        using var answer = await SignInAsync(browser, person);
        var parameters = SignInApi.ReturnParameters(answer);
        Assert.False(parameters.ContainsKey("code"));
        return parameters;
    }

    /// <summary>Redeems a sign-up code as the app does.</summary>
    public static Task<HttpResponseMessage> RedeemAsync(HttpClient client, string code,
        string verifier = TokenServerHost.Verifier) =>
        client.PostAsync(new Uri("/api/v1/registration/provider-handoff", UriKind.Relative),
            new StringContent(new JsonObject { ["registrationCode"] = code, ["codeVerifier"] = verifier }
                .ToJsonString(), System.Text.Encoding.UTF8, "application/json"));

    /// <summary>
    /// Takes a new Google person through the browser, redeems the sign-up code and authorizes
    /// <paramref name="app"/> with the registration token, as the app does.
    /// </summary>
    public async Task<string> StartSignUpAsync(HttpClient browser, HttpClient app, FakeGoogle.Person person)
    {
        var parameters = await HandoffAsync(browser, person);
        using var redeemed = await RedeemAsync(app, parameters["registration_code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var token = (await RegistrationApi.ReadObjectAsync(redeemed))["registrationToken"]!.GetValue<string>();
        app.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return token;
    }

    /// <summary>Fills in details, username and consents with the app's registration token.</summary>
    public static async Task FillStepsAsync(HttpClient app, string username)
    {
        using var details = await RegistrationProfileApi.PutAsync(app, RegistrationProfileApi.Details,
            RegistrationCompletionApi.AdultDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var selection = await RegistrationProfileApi.PutAsync(app, RegistrationProfileApi.Selection,
            new JsonObject { ["username"] = username }.ToJsonString());
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        using var consents = await RegistrationProfileApi.PutAsync(app, RegistrationCompletionApi.Consents,
            RegistrationCompletionApi.RequiredDecisions(await RegistrationCompletionApi.DocumentsAsync(app)));
        Assert.Equal(HttpStatusCode.OK, consents.StatusCode);
    }

    /// <summary>Completes a provider sign-up, which sends no password.</summary>
    public static Task<HttpResponseMessage> CompleteWithoutPasswordAsync(HttpClient app) =>
        RegistrationApi.PostAsync(app, RegistrationCompletionApi.Complete, "{}");

    /// <summary>Signs up a new Google person to the end and returns the account identifier.</summary>
    public async Task<Guid> SignUpAsync(FakeGoogle.Person person, string? username = null)
    {
        using var browser = Browser();
        using var app = Registration.Host.CreateClient();
        username ??= RegistrationCompletionApi.NewUsername();
        await StartSignUpAsync(browser, app, person);
        await FillStepsAsync(app, username);
        using var created = await CompleteWithoutPasswordAsync(app);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await Registration.ScalarAsync<Guid>("SELECT id FROM wecan.users WHERE username = $1", username);
    }

    // Every HTTP client of the host sends its requests to the fake instead of the network. The host's other senders
    // are replaced by recording fakes, so only the OpenIddict client creates clients here.
    // Applied after every other configuration, so the fake replaces whatever primary handler was set up.
    internal sealed class RouteToFake(Func<HttpMessageHandler> createHandler)
        : IPostConfigureOptions<HttpClientFactoryOptions>
    {
        public void PostConfigure(string? name, HttpClientFactoryOptions options) =>
            options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = createHandler());
    }
}
