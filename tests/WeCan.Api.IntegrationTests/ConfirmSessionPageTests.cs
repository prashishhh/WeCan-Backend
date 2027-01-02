using System.Net;
using System.Net.Http.Json;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.SessionConfirmationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// The sign-in page opened with <c>session_confirmation</c>: it accepts only the account of the session, and it never
/// signs anybody in.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ConfirmSessionPageTests
{
    private const string Password = RegistrationCompletionApi.StrongPassword;

    [Fact]
    public async Task OnlyTheAccountOfTheSessionIsAcceptedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        var (otherEmail, otherId) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var hidden = await OpenAsync(browser, await StartedAsync(client));

        // A wrong password, and the right password of another account, leave the person on the page.
        using var wrong = await SignInApi.SubmitAsync(browser, hidden, email, "not the password at all");
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        var wrongPage = await wrong.Content.ReadAsStringAsync();
        AssertPage(wrongPage);
        Assert.Contains("don&#x27;t match", wrongPage, StringComparison.Ordinal);
        using var other = await SignInApi.SubmitAsync(browser, hidden, otherEmail, Password);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        var otherPage = await other.Content.ReadAsStringAsync();
        AssertPage(otherPage);
        Assert.Contains("a different WeCan account", otherPage, StringComparison.Ordinal);
        Assert.DoesNotContain(otherEmail, otherPage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1", otherId));

        // The right one then works, once.
        using var right = await SignInApi.SubmitAsync(browser, hidden, email, Password);
        Assert.Equal("no-referrer", right.Headers.GetValues("Referrer-Policy").Single());
        Code(right);
        using var again = await SignInApi.SubmitAsync(browser, hidden, email, Password);
        AssertReturnedError(again, "invalid_request");
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1", userId));
    }

    [Fact]
    public async Task CancelAndAForeignFormChangeNothingAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var hidden = await OpenAsync(browser, await StartedAsync(client));

        // A form without the page's anti-forgery field is not read.
        using var forged = await SignInApi.SubmitAsync(browser,
            hidden.Where(field => field.Key != "__RequestVerificationToken"), email, Password);
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        AssertPage(await forged.Content.ReadAsStringAsync());

        using var cancelled = await SignInApi.PostAsync(browser, [.. hidden, new("action", "cancel")]);
        AssertReturnedError(cancelled, "access_denied");
    }

    [Theory]
    [InlineData("&session_confirmation=")]
    [InlineData("&session_confirmation=unknown")]
    [InlineData("&session_confirmation={0}&session_confirmation={0}")]
    public async Task AnUnusableValueNeverBecomesASignInAsync(string parameter)
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var value = await StartedAsync(client);

        using var response = await browser.GetAsync(new Uri(TokenServerHost.AuthorizeUri(("state", "state-2"))
            .OriginalString + parameter.Replace("{0}", value, StringComparison.Ordinal), UriKind.Relative));

        // The sign-in form is never shown and nothing that signs in is issued.
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.DoesNotContain("code=", location, StringComparison.Ordinal);
        Assert.DoesNotContain("Welcome back", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.BadRequest,
            response.StatusCode.ToString());
    }

    [Fact]
    public async Task WrongPasswordsAreLimitedAsAtSignInAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var hidden = await OpenAsync(browser, await StartedAsync(client));
        // The sign-in itself was the first attempt.
        for (var attempt = 1; attempt < LoginLimits.AttemptsPerEmail; attempt++)
        {
            using var wrong = await SignInApi.SubmitAsync(browser, hidden, email, "not the password at all");
            Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        }

        using var limited = await SignInApi.SubmitAsync(browser, hidden, email, Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        AssertPage(await limited.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GoogleConfirmsOnlyTheAccountItIsLinkedToAsync()
    {
        await using var api = new GoogleSignInApi();
        var person = GoogleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        using var client = await ProviderLinkApi.GoogleManagerAsync(api, person, Scope);
        LetTheSignInAge(api.Registration);
        var confirmation = await StartedAsync(client);
        using var browser = api.Browser();

        // A Google account without a WeCan account starts no sign-up here.
        using var stranger = await api.SignInAsync(browser, GoogleSignInApi.NewPerson(), Request(confirmation));
        Assert.Equal(HttpStatusCode.OK, stranger.StatusCode);
        var page = await stranger.Content.ReadAsStringAsync();
        AssertPage(page);
        Assert.Contains("isn&#x27;t linked to the WeCan account", page, StringComparison.Ordinal);

        // The app may name the provider to skip the page, and the linked Google account confirms the session.
        using var shortcut = await browser.GetAsync(
            TokenServerHost.AuthorizeUri(Request(confirmation, ("provider", "google"))));
        Assert.Equal(HttpStatusCode.Redirect, shortcut.StatusCode);
        var google = shortcut.Headers.Location!;
        Assert.Equal("accounts.google.com", google.Host);
        using var callback = await GoogleSignInApi.CallbackAsync(browser,
            $"code={Uri.EscapeDataString(api.Google.Approve(google, person))}&state="
            + Uri.EscapeDataString(GoogleSignInApi.State(google)));
        using var answer = await browser.GetAsync(callback.Headers.Location!);
        using var completed = await CompleteAsync(client, Code(answer));
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1", userId));

        // The account can now add a password and then remove Google.
        using var added = await client.PostAsJsonAsync(
            new Uri(ProviderLinkApi.Route + "/password", UriKind.Relative), new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);
        using var unlinked = await client.DeleteAsync(new Uri(ProviderLinkApi.Route + "/google", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, unlinked.StatusCode);
    }

    [Fact]
    public async Task AConfirmedSessionMayDeleteTheAccountAsync()
    {
        await using var api = new SignInApi();
        var (phone, userId) = await api.RegisterByPhoneAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, phone));
        LetTheSignInAge(api.Registration);
        using var before = await AccountDeletionApi.RequestAsync(client);
        await RegistrationApi.AssertProblemAsync(before, HttpStatusCode.Forbidden, "recent_sign_in_required");

        using var completed = await CompleteAsync(client,
            await ProveAsync(browser, await StartedAsync(client), phone));
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        using var requested = await AccountDeletionApi.RequestAsync(client);

        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        Assert.Equal(1, await ConfirmedEventsAsync(api.Registration, userId));
    }
}
