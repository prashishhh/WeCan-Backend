using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ProveAccount: a password opens the page, and never the app.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ProveAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var staff = await StaffAsync(api);
        using var manager = await ManagerAsync(api);
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var html = await ProvenAsync(browser, email);
        Assert.Contains("Your WeCan account", html, StringComparison.Ordinal);
        Assert.True(Offers(html, Deletion));
        Assert.False(Offers(html, Appeal));

        // The person learns the rule and the end, and nothing about reports or the team.
        await SuspendedAsync(staff, userId);
        html = await ProvenAsync(browser, email);
        Assert.Contains("This account is suspended", html, StringComparison.Ordinal);
        Assert.Contains("harassment", html, StringComparison.Ordinal);
        Assert.Contains("8 Jan 2027", html, StringComparison.Ordinal);
        Assert.DoesNotContain(ModerationApi.Why, html, StringComparison.Ordinal);
        Assert.DoesNotContain("Test Member", html, StringComparison.Ordinal);
        Assert.True(Offers(html, Appeal));
        Assert.True(Offers(html, Deletion));

        // An account with a phone number only gets no email, so this page is how it learns of a ban.
        var (phone, phoneId) = await api.RegisterByPhoneAsync();
        await BannedAsync(manager, phoneId);
        html = await ProvenAsync(browser, phone);
        Assert.Contains("This account is banned", html, StringComparison.Ordinal);
        Assert.Contains("scams and asking for money", html, StringComparison.Ordinal);

        // Nobody was signed in, however often the page opened.
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 OR user_id = $2", userId, phoneId));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();

        // A wrong password and an unknown address look the same.
        using var wrong = await ProveAsync(browser, email, "not the password at all");
        using var unknown = await ProveAsync(browser, RegistrationApi.NewAddress());
        var answer = SignInApi.WithoutToken(await HtmlAsync(wrong));
        Assert.Contains("We found no account", answer, StringComparison.Ordinal);
        Assert.Equal(answer, SignInApi.WithoutToken(await HtmlAsync(unknown)));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.account_page_visits WHERE user_id = $1", userId));

        using (var foreign = await browser.PostAsync(new Uri(Page, UriKind.Relative), new FormUrlEncodedContent(
            [new("login", email), new("password", RegistrationCompletionApi.StrongPassword)])))
        {
            await ExpiredAsync(foreign);
        }

        using (var provider = await SubmitAsync(browser, await OpenAsync(browser), Page, ("provider", "google")))
        {
            Assert.Contains("available", await HtmlAsync(provider, HttpStatusCode.BadRequest), StringComparison.Ordinal);
        }

        // Guesses here and on the sign-in page count together.
        for (var guess = 1; guess < 10; guess++)
        {
            using var attempt = await SignInApi.SignInAsync(browser, email, "not the password at all");
            Assert.Equal(HttpStatusCode.OK, attempt.StatusCode);
        }

        using var limited = await ProveAsync(browser, email);
        Assert.Contains("Too many attempts", await HtmlAsync(limited, HttpStatusCode.TooManyRequests),
            StringComparison.Ordinal);
        Assert.NotNull(limited.Headers.RetryAfter);
    }

    [Fact]
    public async Task TheSignInPageLeadsARestrictedPersonHereAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (email, userId) = await api.RegisterAsync();
        await BannedAsync(manager, userId);
        using var browser = api.Browser();

        using var wrong = await SignInApi.SignInAsync(browser, email, "not the password at all");
        Assert.DoesNotContain("banned", await wrong.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var refused = await SignInApi.SignInAsync(browser, email);
        Assert.Null(refused.Headers.Location);
        var html = await HtmlAsync(refused, HttpStatusCode.Forbidden);
        Assert.Contains("This account is banned", html, StringComparison.Ordinal);

        // Its forms work from there.
        using var sent = await SubmitAsync(browser, html, Appeal, ("text", "It was not me."));
        Assert.Contains("We got your message.", await HtmlAsync(sent), StringComparison.Ordinal);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1", userId));
    }
}
