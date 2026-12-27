using System.Net;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// The optional <c>provider</c> parameter of the authorization request: it skips the sign-in page and sends the
/// browser straight to Google or Apple, once.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ProviderShortcutTests
{
    [Theory]
    [InlineData("google", "accounts.google.com")]
    [InlineData("apple", "appleid.apple.com")]
    public async Task AConfiguredProviderGoesStraightOutAsync(string provider, string host)
    {
        await using var api = new AppleSignInApi(withGoogle: true);
        using var browser = api.Browser();

        using var response = await browser.GetAsync(TokenServerHost.AuthorizeUri(("provider", provider)));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(host, response.Headers.Location!.Host);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Theory]
    [InlineData("&provider=facebook")]
    [InlineData("&provider=Google")]
    [InlineData("&provider=")]
    [InlineData("&provider=google&provider=apple")]
    [InlineData("&provider=google&provider=google")]
    public async Task AnUnknownOrRepeatedValueShowsThePageAsync(string parameter)
    {
        await using var api = new AppleSignInApi(withGoogle: true);
        using var browser = api.Browser();

        using var response = await browser.GetAsync(
            new Uri(TokenServerHost.AuthorizeUri().OriginalString + parameter, UriKind.Relative));

        await AssertPageAsync(response);
    }

    [Fact]
    public async Task AnUnconfiguredProviderShowsThePageAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();

        using var response = await browser.GetAsync(TokenServerHost.AuthorizeUri(("provider", "apple")));

        await AssertPageAsync(response);
    }

    [Fact]
    public async Task PromptNoneStillNeedsASignInAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();

        using var response = await browser.GetAsync(
            TokenServerHost.AuthorizeUri(("provider", "google"), ("prompt", "none")));

        Assert.Equal("login_required", SignInApi.ReturnParameters(response)["error"]);
    }

    [Fact]
    public async Task AReturningGooglePersonIsNotSentOutAgainAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();
        using var sent = await browser.GetAsync(TokenServerHost.AuthorizeUri(("provider", "google")));
        var request = sent.Headers.Location!;
        var code = api.Google.Approve(request, GoogleSignInApi.NewPerson());

        using var callback = await GoogleSignInApi.CallbackAsync(browser,
            $"code={Uri.EscapeDataString(code)}&state={Uri.EscapeDataString(GoogleSignInApi.State(request))}");

        // The parameter is left out of the return address, and the rest of the request is unchanged.
        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, callback.Headers.Location!.OriginalString);
        using var answer = await browser.GetAsync(callback.Headers.Location);
        var parameters = SignInApi.ReturnParameters(answer);
        Assert.Equal("google", parameters["provider"]);
        Assert.Equal("state-1", parameters["state"]);
        Assert.True(parameters.ContainsKey("registration_code"));

        // The same address opened again, its ticket used, shows the page.
        using var again = await browser.GetAsync(callback.Headers.Location);
        await AssertPageAsync(again);
    }

    [Fact]
    public async Task AReturningApplePersonIsNotSentOutAgainAsync()
    {
        await using var api = new AppleSignInApi(withGoogle: true);
        using var browser = api.Browser();
        using var sent = await browser.GetAsync(TokenServerHost.AuthorizeUri(("provider", "apple")));
        var request = sent.Headers.Location!;
        var code = api.Apple.Approve(request, AppleSignInApi.NewPerson());

        using var callback = await AppleSignInApi.CallbackAsync(browser, ("code", code),
            ("state", GoogleSignInApi.State(request)));

        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, callback.Headers.Location!.OriginalString);
        using var answer = await browser.GetAsync(callback.Headers.Location);
        Assert.Equal("apple", SignInApi.ReturnParameters(answer)["provider"]);
    }

    [Fact]
    public async Task CancellingAtTheProviderShowsThePageAsync()
    {
        await using var api = new AppleSignInApi(withGoogle: true);
        using var browser = api.Browser();

        using var toGoogle = await browser.GetAsync(TokenServerHost.AuthorizeUri(("provider", "google")));
        using var fromGoogle = await GoogleSignInApi.CallbackAsync(browser, "error=access_denied&state="
            + Uri.EscapeDataString(GoogleSignInApi.State(toGoogle.Headers.Location!)));
        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, fromGoogle.Headers.Location!.OriginalString);
        using var afterGoogle = await browser.GetAsync(fromGoogle.Headers.Location);
        await AssertPageAsync(afterGoogle);

        using var toApple = await browser.GetAsync(TokenServerHost.AuthorizeUri(("provider", "apple")));
        using var fromApple = await AppleSignInApi.CallbackAsync(browser, ("error", "user_cancelled_authorize"),
            ("state", GoogleSignInApi.State(toApple.Headers.Location!)));
        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, fromApple.Headers.Location!.OriginalString);
        using var afterApple = await browser.GetAsync(fromApple.Headers.Location);
        await AssertPageAsync(afterApple);
    }

    private static async Task AssertPageAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Welcome back", html, StringComparison.Ordinal);
        // The request's own provider value never reaches the forms, which post one of their own.
        Assert.DoesNotContain(SignInApi.HiddenFields(html), field => field.Key == "provider");
    }
}
