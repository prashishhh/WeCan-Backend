using System.Net;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using Xunit;
using static WeCan.Api.IntegrationTests.GoogleSignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// CompleteGoogleSignIn end to end against a fake Google: what Google's answer leads to, and every way an answer,
/// a ticket or a return address can be refused.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CompleteGoogleSignInTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();
        var before = await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE event_type = $1 AND user_id IS NULL",
            RegistrationEvents.ProviderStarted);
        var person = NewPerson();

        using var callback = await api.ReturnFromGoogleAsync(browser, person);

        // The callback stores a ticket bound to the request and sends the browser back to it.
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, callback.Headers.Location!.OriginalString);
        var cookie = Assert.Single(callback.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("__Host-wecan-external=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.True(api.Google.TokenRequests == 1, string.Join('\n', api.Google.Calls));
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.external_sign_in_tickets
            WHERE login_provider = 'Google' AND provider_key = $1 AND lower(email) = lower($2) AND used_at IS NULL
              AND expires_at = created_at + interval '5 minutes'
            """, person.Subject, person.Email!));

        // The authorization request takes the ticket: a new person is handed to the app to sign up.
        using var answer = await browser.GetAsync(callback.Headers.Location);
        var parameters = SignInApi.ReturnParameters(answer);
        Assert.Equal("state-1", parameters["state"]);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", parameters["registration_code"]);
        Assert.Equal("google", parameters["provider"]);
        Assert.Equal(3, parameters.Count);
        Assert.Contains(answer.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("__Host-wecan-external=;", StringComparison.Ordinal));
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations
            WHERE method = $1 AND login_provider = 'Google' AND provider_key = $2 AND lower(provider_email) = lower($3)
              AND destination IS NULL AND verified_at = created_at
            """, (short)RegistrationMethod.Google, person.Subject, person.Email!));
        // Events carry no identifiers; the tests that record this one share a collection and never overlap.
        Assert.Equal(before + 1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE event_type = $1 AND user_id IS NULL",
            RegistrationEvents.ProviderStarted));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();

        // A callback without the state the server issued is refused before Google is ever called.
        using var forged = await CallbackAsync(browser, "code=made-up&state=made-up");
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        var forgedPage = await forged.Content.ReadAsStringAsync();
        Assert.Contains("Return to the WeCan app and try again.", forgedPage, StringComparison.Ordinal);
        Assert.False(forged.Headers.Contains("Set-Cookie")
            && forged.Headers.GetValues("Set-Cookie").Any(value => value.Contains("wecan-external", StringComparison.Ordinal)));
        Assert.Equal(0, api.Google.TokenRequests);

        // Cancelling at Google returns to the sign-in page without a ticket and without calling Google again.
        var cancelled = await api.ChooseGoogleAsync(browser);
        using var cancel = await CallbackAsync(browser,
            "error=access_denied&state=" + Uri.EscapeDataString(State(cancelled)));
        Assert.Equal(HttpStatusCode.Redirect, cancel.StatusCode);
        Assert.Equal(TokenServerHost.AuthorizeUri().OriginalString, cancel.Headers.Location!.OriginalString);
        Assert.False(cancel.Headers.TryGetValues("Set-Cookie", out var cancelCookies)
            && cancelCookies.Any(value => value.Contains("wecan-external", StringComparison.Ordinal)));
        Assert.Equal(0, api.Google.TokenRequests);

        // An identity token signed with a key Google never published is refused, and no ticket is stored.
        var person = NewPerson();
        api.Google.SignWithUnknownKey = true;
        using var forgedToken = await api.ReturnFromGoogleAsync(browser, person);
        api.Google.SignWithUnknownKey = false;
        Assert.False(forgedToken.Headers.TryGetValues("Set-Cookie", out var forgedCookies)
            && forgedCookies.Any(value => value.Contains("wecan-external", StringComparison.Ordinal)));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.external_sign_in_tickets WHERE provider_key = $1", person.Subject));

        // Google's answer belongs to the browser that started the sign-in: another browser, such as a victim sent
        // an attacker's link, gets no ticket and Google is not called.
        var started = await api.ChooseGoogleAsync(browser);
        var stolen = api.Google.Approve(started, NewPerson());
        var calls = api.Google.TokenRequests;
        using var victim = api.Browser();
        using var planted = await CallbackAsync(victim,
            $"code={Uri.EscapeDataString(stolen)}&state={Uri.EscapeDataString(State(started))}");
        Assert.False(planted.Headers.TryGetValues("Set-Cookie", out var plantedCookies)
            && plantedCookies.Any(value => value.StartsWith("__Host-wecan-external=", StringComparison.Ordinal)
                && !value.StartsWith("__Host-wecan-external=;", StringComparison.Ordinal)));
        Assert.Equal(calls, api.Google.TokenRequests);

        // Google's answer works once: replaying the same callback is refused.
        var request = await api.ChooseGoogleAsync(browser);
        var code = api.Google.Approve(request, NewPerson());
        var query = $"code={Uri.EscapeDataString(code)}&state={Uri.EscapeDataString(State(request))}";
        using var first = await CallbackAsync(browser, query);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        using var replayed = await CallbackAsync(browser, query);
        Assert.False(replayed.Headers.TryGetValues("Set-Cookie", out var replayCookies)
            && replayCookies.Any(value => value.StartsWith("__Host-wecan-external=", StringComparison.Ordinal)
                && !value.StartsWith("__Host-wecan-external=;", StringComparison.Ordinal)));

        // Without the Google settings the route does not exist and the page offers no Google button.
        await using var off = new SignInApi();
        using var offBrowser = off.Browser();
        using var missing = await CallbackAsync(offBrowser, "code=a&state=b");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var page = await offBrowser.GetAsync(TokenServerHost.AuthorizeUri());
        Assert.DoesNotContain("Continue with Google", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
