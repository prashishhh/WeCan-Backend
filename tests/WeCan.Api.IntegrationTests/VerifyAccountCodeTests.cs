using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>VerifyAccountCode: the right code opens the page once, and cannot set a password.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class VerifyAccountCodeTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (email, userId) = await PasswordResetApi.AccountAsync(api);
        await BannedAsync(manager, userId);
        using var browser = api.Browser();
        var (form, code) = await SentAsync(api, browser, email);

        using var opened = await SubmitAsync(browser, form, CodeCheck, ("code", code));

        var html = await HtmlAsync(opened);
        Assert.Contains("This account is banned", html, StringComparison.Ordinal);
        Assert.True(Offers(html, Deletion));
        // The pass that a code gives for a new password is used up.
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.password_reset_tokens WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1", userId));

        using var again = await SubmitAsync(browser, form, CodeCheck, ("code", code));
        Assert.Contains("wrong or expired", await HtmlAsync(again, HttpStatusCode.BadRequest), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await PasswordResetApi.AccountAsync(api);
        using var browser = api.Browser();
        var (form, code) = await SentAsync(api, browser, email);
        var guess = code == "000000" ? "000001" : "000000";
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await SubmitAsync(browser, form, CodeCheck, ("code", guess));
            Assert.Contains("wrong or expired", await HtmlAsync(wrong, HttpStatusCode.BadRequest),
                StringComparison.Ordinal);
        }

        // Five guesses end the code, so the right one is too late.
        using (var late = await SubmitAsync(browser, form, CodeCheck, ("code", code)))
        {
            await HtmlAsync(late, HttpStatusCode.BadRequest);
        }

        using (var foreign = await browser.PostAsync(new Uri(CodeCheck, UriKind.Relative),
            new FormUrlEncodedContent([new("request", Guid.NewGuid().ToString()), new("code", code)])))
        {
            await ExpiredAsync(foreign);
        }

        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.account_page_visits WHERE user_id = $1", userId));
    }

    private static async Task<(string Form, string Code)> SentAsync(SignInApi api, HttpClient browser, string email)
    {
        using var sent = await SubmitAsync(browser, await OpenAsync(browser), Codes, ("login", email));
        return (await HtmlAsync(sent), await PasswordResetApi.EmailedCodeAsync(api.Registration, email));
    }
}
