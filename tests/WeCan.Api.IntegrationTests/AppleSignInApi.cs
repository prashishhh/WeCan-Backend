using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// The API with the token server and Apple sign-in on, its calls to Apple answered by <see cref="FakeApple"/>.
/// Drives the browser through the whole round trip: the sign-in page, the choice of Apple, the person's approval at
/// Apple, Apple's form post to the callback and the return to the authorization request.
/// </summary>
internal sealed class AppleSignInApi : IAsyncDisposable
{
    public const string CallbackPath = "/connect/callback/apple";

    public AppleSignInApi(params (string Key, string Value)[] overrides) : this(false, overrides)
    {
    }

    /// <param name="withGoogle">Whether Google sign-in is on too, answered by its own fake.</param>
    /// <param name="overrides">Settings that replace the defaults.</param>
    public AppleSignInApi(bool withGoogle, params (string Key, string Value)[] overrides)
    {
        RegistrationApi? created = null;
        Apple = new FakeApple(() => created!.Clock.GetUtcNow());
        Google = withGoogle ? new FakeGoogle(() => created!.Clock.GetUtcNow()) : null;
        created = new RegistrationApi(null,
            services => services.AddSingleton<IPostConfigureOptions<HttpClientFactoryOptions>>(
                new GoogleSignInApi.RouteToFake(() => new ByHost(Apple.CreateHandler(), Google?.CreateHandler()))),
            [.. TokenServerHost.Settings().Select(setting => (setting.Key, setting.Value)), .. Apple.Settings,
                .. withGoogle ? FakeGoogle.Settings : [], .. overrides]);
        Registration = created;
    }

    public FakeApple Apple { get; }

    /// <summary>The fake Google, when Google sign-in is on too.</summary>
    public FakeGoogle? Google { get; }

    public RegistrationApi Registration { get; }

    public HttpClient Browser() => TokenServerHost.Client(Registration.Host);

    public async ValueTask DisposeAsync()
    {
        await Registration.DisposeAsync();
        Apple.Dispose();
        Google?.Dispose();
    }

    // Sends Apple's addresses to the fake Apple and every other address to the fake Google, when there is one.
    private sealed class ByHost(HttpMessageHandler apple, HttpMessageHandler? google) : DelegatingHandler
    {
        private readonly HttpMessageInvoker appleInvoker = new(apple);
        private readonly HttpMessageInvoker? googleInvoker = google is null ? null : new(google);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            request.RequestUri!.Host == "appleid.apple.com" || googleInvoker is null
                ? appleInvoker.SendAsync(request, cancellationToken)
                : googleInvoker.SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                appleInvoker.Dispose();
                googleInvoker?.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>An Apple person who has never used WeCan, sharing an address or hiding it behind Apple's relay.</summary>
    public static FakeApple.Person NewPerson(bool privateRelay = false) => new(
        $"000{Random.Shared.Next(100000, 999999)}.{Guid.NewGuid():N}.{Random.Shared.Next(1000, 9999)}",
        privateRelay ? $"{Guid.NewGuid():N}"[..10] + "@privaterelay.appleid.com" : RegistrationApi.NewAddress("Apple"),
        privateRelay);

    /// <summary>
    /// Opens the sign-in page, asking for the given scope when there is one, chooses Apple and returns the address of
    /// Apple's authorization request.
    /// </summary>
    public async Task<Uri> ChooseAppleAsync(HttpClient browser, string? scope = null)
    {
        using var page = await browser.GetAsync(scope is null
            ? TokenServerHost.AuthorizeUri()
            : TokenServerHost.AuthorizeUri(("scope", scope)));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("Continue with Apple", html, StringComparison.Ordinal);
        using var chosen = await SignInApi.PostAsync(browser,
            [.. GoogleSignInApi.GoogleForm(html), new("provider", "apple")]);
        Assert.True(chosen.StatusCode == HttpStatusCode.Redirect, await chosen.Content.ReadAsStringAsync()
            + string.Join('\n', Apple.Calls));
        LastChallengeCookies = chosen.Headers.TryGetValues("Set-Cookie", out var cookies) ? [.. cookies] : [];
        return chosen.Headers.Location!;
    }

    /// <summary>The cookies set when the browser was last sent to Apple.</summary>
    public IReadOnlyList<string> LastChallengeCookies { get; private set; } = [];

    /// <summary>Posts Apple's form to the callback, as the browser does, and returns the callback's answer.</summary>
    public static Task<HttpResponseMessage> CallbackAsync(HttpClient browser,
        params (string Name, string Value)[] fields) =>
        browser.PostAsync(new Uri(CallbackPath, UriKind.Relative),
            new FormUrlEncodedContent(fields.Select(field => KeyValuePair.Create(field.Name, field.Value))));

    /// <summary>Chooses Apple, approves at Apple and returns the callback's answer.</summary>
    public async Task<HttpResponseMessage> ReturnFromAppleAsync(HttpClient browser, FakeApple.Person person,
        string? scope = null)
    {
        var request = await ChooseAppleAsync(browser, scope);
        var code = Apple.Approve(request, person);
        return await CallbackAsync(browser, ("code", code), ("state", GoogleSignInApi.State(request)));
    }

    /// <summary>The whole round trip: returns the answer of the authorization request after the callback.</summary>
    public async Task<HttpResponseMessage> SignInAsync(HttpClient browser, FakeApple.Person person,
        string? scope = null)
    {
        using var callback = await ReturnFromAppleAsync(browser, person, scope);
        Assert.True(callback.StatusCode == HttpStatusCode.Redirect, await callback.Content.ReadAsStringAsync()
            + string.Join('\n', Apple.Calls));
        var back = callback.Headers.Location!;
        Assert.StartsWith("/connect/authorize?", back.OriginalString, StringComparison.Ordinal);
        return await browser.GetAsync(back);
    }

    /// <summary>Signs up a new Apple person to the end and returns the account identifier.</summary>
    public async Task<Guid> SignUpAsync(FakeApple.Person person, string? username = null)
    {
        using var browser = Browser();
        using var app = Registration.Host.CreateClient();
        username ??= RegistrationCompletionApi.NewUsername();
        using var answer = await SignInAsync(browser, person);
        var parameters = SignInApi.ReturnParameters(answer);
        using var redeemed = await GoogleSignInApi.RedeemAsync(app, parameters["registration_code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        app.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            (await RegistrationApi.ReadObjectAsync(redeemed))["registrationToken"]!.GetValue<string>());
        await GoogleSignInApi.FillStepsAsync(app, username);
        using var created = await GoogleSignInApi.CompleteWithoutPasswordAsync(app);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await Registration.ScalarAsync<Guid>("SELECT id FROM wecan.users WHERE username = $1", username);
    }
}
