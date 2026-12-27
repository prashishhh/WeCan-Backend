using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Password sign-in on the sign-in page (step 2B), from the authorization request to tokens, through the real
/// pipeline on the disposable database. Accounts come from real registration, so the documents collection applies.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SignInTests
{
    private const string WrongPassword = "not the right password at all";
    private const string PageMessage =
        "That email or phone number and password don&#x27;t match. Check them and try again.";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();

        // Any spelling of the address works, as registration stores one lookup key for all of them.
        using var response = await SignInAsync(browser, email.ToUpperInvariant());

        var returned = ReturnParameters(response);
        Assert.Equal("state-1", returned["state"]);
        Assert.False(returned.ContainsKey("error"));
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.user_security_events
            WHERE user_id = $1 AND event_type = 'login.succeeded' AND session_id IS NULL
            """, userId));

        // The app redeems the code with its PKCE verifier and gets a 15-minute access token for this account.
        using var redeemed = await RedeemAsync(browser, returned["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var tokens = JsonNode.Parse(await redeemed.Content.ReadAsStringAsync())!;
        Assert.Equal("Bearer", tokens["token_type"]!.GetValue<string>());
        Assert.Equal(900, tokens["expires_in"]!.GetValue<int>());
        Assert.Null(tokens["id_token"]);
        var access = tokens["access_token"]!.GetValue<string>();
        Assert.Equal("at+jwt", Segment(access, 0)["typ"]!.GetValue<string>());
        var claims = Segment(access, 1);
        Assert.Equal(userId.ToString("D"), claims["sub"]!.GetValue<string>());
        Assert.Equal(TokenServerHost.Issuer, claims["iss"]!.GetValue<string>());
        Assert.Contains("wecan-tests", claims["aud"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(["offline_access", "profile:read"], claims["scope"]!.GetValue<string>().Split(' ')
            .Order(StringComparer.Ordinal));
        Assert.Null(claims["email"]);

        // The refresh token rotates: the new one works and the used one is refused.
        var refresh = tokens["refresh_token"]!.GetValue<string>();
        using var refreshed = await RefreshAsync(browser, refresh);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var next = JsonNode.Parse(await refreshed.Content.ReadAsStringAsync())!;
        var rotated = next["refresh_token"]!.GetValue<string>();
        Assert.NotEqual(refresh, rotated);
        Assert.Equal(userId.ToString("D"), Segment(next["access_token"]!.GetValue<string>(), 1)["sub"]!.GetValue<string>());

        // Using an old refresh token again, after the token server's 30-second grace for a lost response, means it
        // was copied, so the whole sign-in is ended: the newest token stops working too.
        api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        using var reused = await RefreshAsync(browser, refresh);
        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
        using var afterReuse = await RefreshAsync(browser, rotated);
        Assert.Equal(HttpStatusCode.BadRequest, afterReuse.StatusCode);

        // A code works once.
        using var again = await RedeemAsync(browser, returned["code"]);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task ReplayedCodeEndsTheSignInItStartedAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var response = await SignInAsync(browser, email);
        var code = ReturnParameters(response)["code"];
        using var redeemed = await RedeemAsync(browser, code);
        var refresh = JsonNode.Parse(await redeemed.Content.ReadAsStringAsync())!["refresh_token"]!.GetValue<string>();

        // A second use of a code means it leaked. The tokens it already produced are revoked (RFC 6749 4.1.2).
        using var replayed = await RedeemAsync(browser, code);
        using var refreshed = await RefreshAsync(browser, refresh);

        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, refreshed.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();

        using var wrong = await SignInAsync(browser, email, WrongPassword);
        using var unknown = await SignInAsync(browser, RegistrationApi.NewAddress(), WrongPassword);
        using var malformed = await SignInAsync(browser, "not-an-address", WrongPassword);

        // A wrong password, an unknown address and a malformed one give the same page, apart from the address typed
        // back into it, and never a code.
        foreach (var response in new[] { wrong, unknown, malformed })
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Null(response.Headers.Location);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains(PageMessage, html, StringComparison.Ordinal);
            Assert.DoesNotContain(WrongPassword, html, StringComparison.Ordinal);
        }

        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'login.failed'",
            userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'login.succeeded'",
            userId));
    }

    [Fact]
    public async Task WrongPasswordAndUnknownAddressGiveIdenticalPagesAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        var unknown = RegistrationApi.NewAddress();
        using var browser = api.Browser();

        using var wrong = await SignInAsync(browser, email, WrongPassword);
        using var missing = await SignInAsync(browser, unknown, WrongPassword);

        Assert.Equal(WithoutToken(await wrong.Content.ReadAsStringAsync()).Replace(email, "ADDRESS", StringComparison.Ordinal),
            WithoutToken(await missing.Content.ReadAsStringAsync()).Replace(unknown, "ADDRESS", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PostWithoutAntiforgeryTokenChecksNothingAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var hidden = await OpenAsync(browser);

        // A forged post from another site carries neither a valid field nor, under SameSite=Strict, the cookie.
        using var missingField = await SubmitAsync(browser,
            hidden.Where(field => field.Key != "__RequestVerificationToken"), email, StrongPassword);
        using var stranger = TokenServerHost.Client(api.Registration.Host);
        using var missingCookie = await SubmitAsync(stranger, hidden, email, StrongPassword);

        foreach (var response in new[] { missingField, missingCookie })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Null(response.Headers.Location);
            Assert.Contains("This page expired.", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type LIKE 'login.%'",
            userId));
    }

    [Fact]
    public async Task ForgotPasswordReturnsToTheAppWithTheTypedLoginAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var page = await browser.GetAsync(TokenServerHost.AuthorizeUri());
        Assert.Contains("value=\"forgot-password\"", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var hidden = await OpenAsync(browser);

        // A typed password is ignored: nothing is checked, counted or recorded, and no code is issued.
        using var response = await PostAsync(browser, [.. hidden, new("login", $"  {email} "),
            new("password", WrongPassword), new("action", "forgot-password")]);
        var parameters = ReturnParameters(response);
        Assert.Equal("requested", parameters["password_reset"]);
        Assert.Equal(email, parameters["login_hint"]);
        Assert.Equal(hidden.Single(field => field.Key == "state").Value, parameters["state"]);
        Assert.False(parameters.ContainsKey("code"));
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type LIKE 'login.%'",
            userId));

        // Without a typed login the app opens an empty reset screen.
        using var empty = await PostAsync(browser, [.. await OpenAsync(browser), new("action", "forgot-password")]);
        Assert.False(ReturnParameters(empty).ContainsKey("login_hint"));
    }

    [Fact]
    public async Task CancelReturnsToTheAppWithoutSigningInAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var hidden = await OpenAsync(browser);

        // Even with the right password typed, action=cancel checks nothing, records nothing and issues no code.
        using var response = await PostAsync(browser, [.. hidden, new("login", email),
            new("password", StrongPassword), new("action", "cancel")]);
        var parameters = ReturnParameters(response);
        Assert.Equal("access_denied", parameters["error"]);
        Assert.Equal(hidden.Single(field => field.Key == "state").Value, parameters["state"]);
        Assert.False(parameters.ContainsKey("code"));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type LIKE 'login.%'",
            userId));
    }

    [Fact]
    public async Task ForgotPasswordNeedsTheAntiforgeryTokenAsync()
    {
        await using var api = new SignInApi();
        using var browser = api.Browser();
        var hidden = await OpenAsync(browser);

        using var response = await PostAsync(browser, [.. hidden.Where(field => field.Key != "__RequestVerificationToken"),
            new("login", "someone@example.com"), new("action", "forgot-password")]);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task TamperedRequestIsCheckedAgainOnPostAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        var hidden = await OpenAsync(browser);

        // The hidden fields are only a copy. The token server validates the posted request as if it were new.
        foreach (var (name, value) in new[]
                 {
                     ("redirect_uri", "https://attacker.example/callback"),
                     ("code_challenge_method", "plain"),
                     ("client_id", "someone-else")
                 })
        {
            var changed = hidden.Select(field => field.Key == name ? KeyValuePair.Create(name, value) : field);
            using var response = await SubmitAsync(browser, changed, email, StrongPassword);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest
                || !response.Headers.Location!.Query.Contains("code=", StringComparison.Ordinal), name);
            Assert.DoesNotContain("attacker.example", response.Headers.Location?.OriginalString ?? string.Empty,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EmailLimitTreatsUnknownAddressesTheSameAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        await using var other = new SignInApi();
        var unknown = RegistrationApi.NewAddress();

        // Each address allows ten attempts in the window, whether or not it has an account. The eleventh is refused
        // before the password is checked, even when it is right.
        var existing = await AttemptsUntilLimitedAsync(api.Browser(), email, StrongPassword);
        var missing = await AttemptsUntilLimitedAsync(other.Browser(), unknown, StrongPassword);

        Assert.Equal(LoginLimits.AttemptsPerEmail + 1, existing.Attempt);
        Assert.Equal(LoginLimits.AttemptsPerEmail + 1, missing.Attempt);
        Assert.InRange(existing.RetryAfter, 1, 15 * 60);
        Assert.Equal(WithoutToken(existing.Html).Replace(email, "ADDRESS", StringComparison.Ordinal),
            WithoutToken(missing.Html).Replace(unknown, "ADDRESS", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NetworkLimitSpansAddressesAsync()
    {
        await using var api = new SignInApi();
        using var browser = api.Browser();

        var attempt = 0;
        HttpStatusCode status;
        do
        {
            attempt++;
            using var response = await SignInAsync(browser, RegistrationApi.NewAddress(), WrongPassword);
            status = response.StatusCode;
        }
        while (status != HttpStatusCode.TooManyRequests && attempt <= LoginLimits.AttemptsPerAddress);

        Assert.Equal(HttpStatusCode.TooManyRequests, status);
        Assert.Equal(LoginLimits.AttemptsPerAddress + 1, attempt);
    }

    [Fact]
    public async Task SuspendedAccountIsToldOnlyAfterTheRightPasswordAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await OwnerExecuteAsync($"UPDATE wecan.users SET status = 2 WHERE id = '{userId:D}'");
        using var browser = api.Browser();

        using var wrong = await SignInAsync(browser, email, WrongPassword);
        using var right = await SignInAsync(browser, email);

        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Contains(PageMessage, await wrong.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, right.StatusCode);
        Assert.Null(right.Headers.Location);
        Assert.Contains("can&#x27;t sign in right now", await right.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'login.refused'",
            userId));
    }

    [Fact]
    public async Task WrongPkceVerifierCannotRedeemTheCodeAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var response = await SignInAsync(browser, email);
        var code = ReturnParameters(response)["code"];

        using var stolen = await RedeemAsync(browser, code, verifier: new string('a', 43));

        Assert.Equal(HttpStatusCode.BadRequest, stolen.StatusCode);
        Assert.Null(JsonNode.Parse(await stolen.Content.ReadAsStringAsync())!["access_token"]);
    }

    [Fact]
    public async Task PromptNoneIsAnsweredWithLoginRequiredAsync()
    {
        await using var api = new SignInApi();
        using var browser = api.Browser();

        using var response = await browser.GetAsync(TokenServerHost.AuthorizeUri(("prompt", "none")));

        var returned = ReturnParameters(response);
        Assert.Equal("login_required", returned["error"]);
        Assert.False(returned.ContainsKey("code"));
    }

    [Fact]
    public async Task PasswordAndAddressNeverReachLogsAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        var logs = new GlobalExceptionHandlerTests.CapturedLogs();
        await using var logged = api.Registration.Host.WithWebHostBuilder(builder => builder.ConfigureLogging(logging =>
            logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs)));
        using var browser = TokenServerHost.Client(logged);

        using var wrong = await SignInAsync(browser, email, WrongPassword);
        using var right = await SignInAsync(browser, email);
        using var redeemed = await RedeemAsync(browser, ReturnParameters(right)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);

        Assert.NotEmpty(logs.Entries);
        foreach (var secret in new[] { WrongPassword, StrongPassword, email, TokenServerHost.Verifier })
        {
            Assert.DoesNotContain(logs.Entries, entry => entry.Text.Contains(secret, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static async Task<(int Attempt, int RetryAfter, string Html)> AttemptsUntilLimitedAsync(
        HttpClient browser, string email, string password)
    {
        using (browser)
        {
            for (var attempt = 1; attempt <= LoginLimits.AttemptsPerEmail + 1; attempt++)
            {
                using var response = await SignInAsync(browser, email, attempt <= LoginLimits.AttemptsPerEmail
                    ? WrongPassword : password);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    Assert.Null(response.Headers.Location);
                    return (attempt, (int)response.Headers.RetryAfter!.Delta!.Value.TotalSeconds,
                        await response.Content.ReadAsStringAsync());
                }

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }

            return (int.MaxValue, 0, string.Empty);
        }
    }
}
