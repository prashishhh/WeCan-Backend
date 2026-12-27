using System.Net;
using WeCan.Domain.Features.Registration;
using Xunit;
using static WeCan.Api.IntegrationTests.AppleSignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// CompleteAppleSignIn end to end against a fake Apple: Apple's form post, the signed client assertion, and every way
/// an answer can be refused.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CompleteAppleSignInTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new AppleSignInApi();
        using var browser = api.Browser();
        var person = NewPerson();

        using var callback = await api.ReturnFromAppleAsync(browser, person);

        // Apple posts its answer from its own site, so the OpenIddict correlation cookie that binds the answer to
        // this browser must be sent on a cross-site POST: SameSite=None, and therefore Secure.
        var correlation = Assert.Single(api.LastChallengeCookies,
            value => value.StartsWith("OpenIddict.Client", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("samesite=none", correlation, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", correlation, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", correlation, StringComparison.OrdinalIgnoreCase);

        // Apple's form post leads to a ticket bound to the request and a redirect back to it.
        Assert.True(callback.StatusCode == HttpStatusCode.Redirect, await callback.Content.ReadAsStringAsync()
            + string.Join('\n', api.Apple.Calls));
        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, callback.Headers.Location!.OriginalString);
        Assert.Contains(callback.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("__Host-wecan-external=", StringComparison.Ordinal)
                && value.Contains("httponly", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, api.Apple.TokenRequests);

        // The code was exchanged with a client assertion signed by the configured key, as Apple requires.
        var assertion = Assert.IsType<Microsoft.IdentityModel.JsonWebTokens.JsonWebToken>(api.Apple.LastAssertion);
        Assert.Equal("ES256", assertion.Alg);
        Assert.Equal(FakeApple.KeyId, assertion.Kid);
        Assert.Equal(FakeApple.TeamId, assertion.Issuer);
        Assert.Equal(FakeApple.ClientId, assertion.Subject);

        // Apple's string "true" counts as a verified address.
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.external_sign_in_tickets
            WHERE login_provider = 'Apple' AND provider_key = $1 AND lower(email) = lower($2) AND used_at IS NULL
            """, person.Subject, person.Email!));

        // A new person is handed to the app to sign up, with an Apple draft.
        using var answer = await browser.GetAsync(callback.Headers.Location);
        var parameters = SignInApi.ReturnParameters(answer);
        Assert.Equal("state-1", parameters["state"]);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", parameters["registration_code"]);
        Assert.Equal("apple", parameters["provider"]);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations
            WHERE method = $1 AND login_provider = 'Apple' AND provider_key = $2 AND destination IS NULL
            """, (short)RegistrationMethod.Apple, person.Subject));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        // Google is on too, so an Apple answer can be brought to Google's callback.
        await using var api = new AppleSignInApi(withGoogle: true);
        using var browser = api.Browser();

        // A post without the state the server issued is refused before Apple is ever called.
        using var forged = await CallbackAsync(browser, ("code", "made-up"), ("state", "made-up"));
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Contains("Apple sign-in didn", await forged.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Equal(0, api.Apple.TokenRequests);

        // Cancelling at Apple returns to the sign-in page without a ticket.
        var cancelled = await api.ChooseAppleAsync(browser);
        using var cancel = await CallbackAsync(browser, ("error", "user_cancelled_authorize"),
            ("state", GoogleSignInApi.State(cancelled)));
        Assert.Equal(HttpStatusCode.Redirect, cancel.StatusCode);
        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, cancel.Headers.Location!.OriginalString);
        Assert.False(cancel.Headers.TryGetValues("Set-Cookie", out var cancelCookies)
            && cancelCookies.Any(value => value.StartsWith("__Host-wecan-external=", StringComparison.Ordinal)
                && !value.StartsWith("__Host-wecan-external=;", StringComparison.Ordinal)));
        Assert.Equal(0, api.Apple.TokenRequests);

        // Apple's answer belongs to the browser that started the sign-in: another browser gets no ticket.
        var started = await api.ChooseAppleAsync(browser);
        var stolen = api.Apple.Approve(started, NewPerson());
        using var victim = api.Browser();
        using var planted = await CallbackAsync(victim, ("code", stolen), ("state", GoogleSignInApi.State(started)));
        Assert.False(planted.Headers.TryGetValues("Set-Cookie", out var plantedCookies)
            && plantedCookies.Any(value => value.StartsWith("__Host-wecan-external=", StringComparison.Ordinal)
                && !value.StartsWith("__Host-wecan-external=;", StringComparison.Ordinal)));
        Assert.Equal(0, api.Apple.TokenRequests);

        // A GET to Apple's callback is not a route: Apple only posts, so nothing answers it as a sign-in.
        using var get = await browser.GetAsync(new Uri(CallbackPath + "?code=a&state=b", UriKind.Relative));
        Assert.NotEqual(HttpStatusCode.Redirect, get.StatusCode);
        Assert.False(get.IsSuccessStatusCode);
        Assert.Equal(0, api.Apple.TokenRequests);

        // With both providers on, an Apple answer brought to Google's callback is refused there: each callback
        // takes only its own provider's answers, and no ticket is stored.
        var person = NewPerson();
        var request = await api.ChooseAppleAsync(browser);
        var code = api.Apple.Approve(request, person);
        using var wrongPath = await GoogleSignInApi.CallbackAsync(browser,
            $"code={Uri.EscapeDataString(code)}&state={Uri.EscapeDataString(GoogleSignInApi.State(request))}");
        Assert.False(wrongPath.Headers.TryGetValues("Set-Cookie", out var mixedCookies)
            && mixedCookies.Any(value => value.StartsWith("__Host-wecan-external=", StringComparison.Ordinal)
                && !value.StartsWith("__Host-wecan-external=;", StringComparison.Ordinal)));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.external_sign_in_tickets WHERE provider_key = $1", person.Subject));

        Assert.Equal(0, api.Apple.TokenRequests);
        Assert.Equal(0, api.Google!.TokenRequests);

        // Without the Apple settings the route does not exist and the page offers no Apple button.
        await using var off = new SignInApi();
        using var offBrowser = off.Browser();
        using var missing = await CallbackAsync(offBrowser, ("code", "a"), ("state", "b"));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var page = await offBrowser.GetAsync(TokenServerHost.AuthorizeUri());
        Assert.DoesNotContain("Continue with Apple", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
