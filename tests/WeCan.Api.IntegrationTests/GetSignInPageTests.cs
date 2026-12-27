using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The sign-in form shown for an authorization request (step 2B).</summary>
public sealed class GetSignInPageTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var host = TokenServerHost.Create();
        using var browser = TokenServerHost.Client(host);

        using var response = await browser.GetAsync(TokenServerHost.AuthorizeUri(
            ("login_hint", " Person@Example.COM "), ("password", "planted"), ("login", "planted")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<form method=\"post\" action=\"/connect/authorize\"", html, StringComparison.Ordinal);
        Assert.Contains("autocomplete=\"current-password\"", html, StringComparison.Ordinal);
        // The hint fills in the address, normalized as registration stores it.
        Assert.Contains("value=\"Person@example.com\"", html, StringComparison.Ordinal);

        // The request travels on as hidden fields, without any copy of the page's own fields.
        var hidden = HiddenFields(html).ToDictionary(field => field.Key, field => field.Value);
        Assert.Equal(TokenServerHost.Challenge, hidden["code_challenge"]);
        Assert.Equal("state-1", hidden["state"]);
        Assert.False(hidden.ContainsKey("password"));
        Assert.False(hidden.ContainsKey("login"));
        Assert.Contains("<label for=\"login\">Email or phone number</label>", html, StringComparison.Ordinal);
        Assert.Contains("type=\"text\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("planted", html, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(hidden["__RequestVerificationToken"]));

        // The keyboard's Go key presses the first button of the form, so that one must be "Sign in".
        Assert.StartsWith("<button type=\"submit\" class=\"submit\">Sign in</button>",
            html[html.IndexOf("<button", StringComparison.Ordinal)..], StringComparison.Ordinal);
        // The phone's browser window has its own Cancel or X, so the page offers no second one.
        Assert.DoesNotContain("value=\"cancel\"", html, StringComparison.Ordinal);
        // The policy refuses style attributes, so none may be written.
        Assert.DoesNotContain(" style=", html, StringComparison.OrdinalIgnoreCase);

        // Never cached, framed, scripted or sent on as a referrer.
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.StartsWith("default-src 'none'; style-src 'sha256-",
            response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(),
            StringComparison.Ordinal);
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);

        // The only cookie is the anti-forgery one: HTTPS only, not readable by scripts, never sent cross-site.
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("__Host-wecan-signin=", cookie, StringComparison.Ordinal);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var host = TokenServerHost.Create();
        using var browser = TokenServerHost.Client(host);

        // An unknown client or return address is refused by the token server, with no form and no redirect.
        using var unknownClient = await browser.GetAsync(TokenServerHost.AuthorizeUri(("client_id", "someone-else")));
        using var unknownReturn = await browser.GetAsync(
            TokenServerHost.AuthorizeUri(("redirect_uri", "https://attacker.example/callback")));
        // A request without PKCE never reaches the form either.
        using var noPkce = await browser.GetAsync(TokenServerHost.AuthorizeUri(("code_challenge", null)));

        foreach (var response in new[] { unknownClient, unknownReturn })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Null(response.Headers.Location);
            Assert.DoesNotContain("<form", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.NotEqual(HttpStatusCode.OK, noPkce.StatusCode);
        Assert.DoesNotContain("<form", await noPkce.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HintAndParametersCannotInjectMarkupAsync()
    {
        await using var host = TokenServerHost.Create();
        using var browser = TokenServerHost.Client(host);

        using var response = await browser.GetAsync(TokenServerHost.AuthorizeUri(
            ("login_hint", "\"><script>alert(1)</script>@example.com"), ("state", "\"><script>alert(2)</script>")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("\"><script>alert(2)</script>", HiddenFields(html).Single(field => field.Key == "state").Value);
    }
}
