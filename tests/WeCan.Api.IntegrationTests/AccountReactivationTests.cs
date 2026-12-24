using System.Net;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountDeactivationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// What follows a deactivation: the choice on the sign-in page, which only reactivates the account when the person
/// presses "Reactivate my account".
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AccountReactivationTests
{
    private static Task<long> ReactivatedEventsAsync(RegistrationApi api, Guid userId) => api.CountAsync(
        "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
        userId, AccountEvents.Reactivated);

    [Fact]
    public async Task SigningInOffersTheChoiceAndOnlyReactivatingSignsInAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await DeactivatedAsync(api.Registration, email);

        // The right password shows the choice and starts no session.
        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email);
        var fields = await ChoiceAsync(page);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(3, await AccountDeletionApi.StatusAsync(api.Registration, userId));

        // A wrong password says nothing about the deactivation.
        using var wrongBrowser = api.Browser();
        using var wrong = await SignInApi.SignInAsync(wrongBrowser, email, "not the password at all");
        Assert.DoesNotContain("deactivated", await wrong.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // "Not now" goes back to the app with nothing changed.
        using var declined = await AccountDeletionApi.ChooseAsync(browser, fields, "stay-deactivated");
        Assert.Equal("access_denied", SignInApi.ReturnParameters(declined)["error"]);
        Assert.Equal(3, await AccountDeletionApi.StatusAsync(api.Registration, userId));

        // "Reactivate my account" makes it active again and signs in.
        using var reactivateBrowser = api.Browser();
        using var reactivatePage = await SignInApi.SignInAsync(reactivateBrowser, email);
        var reactivate = await ChoiceAsync(reactivatePage);
        using var reactivated = await AccountDeletionApi.ChooseAsync(reactivateBrowser, reactivate, "reactivate");
        using var redeemed = await SignInApi.RedeemAsync(reactivateBrowser,
            SignInApi.ReturnParameters(reactivated)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE id = $1 AND status = 1 AND deactivated_at IS NULL", userId));
        Assert.Equal(1, await ReactivatedEventsAsync(api.Registration, userId));
        Assert.Contains(api.Registration.Sender.DeactivationNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase)
            && notice.Notice == DeactivationNotice.Reactivated);

        // The choice works once.
        using var replayBrowser = api.Browser();
        using var replay = await AccountDeletionApi.ChooseAsync(replayBrowser, reactivate, "reactivate");
        Assert.NotEqual(HttpStatusCode.Redirect, replay.StatusCode);
        Assert.Equal(1, await ReactivatedEventsAsync(api.Registration, userId));

        // From then on the password signs in as usual.
        using var laterBrowser = api.Browser();
        await SignInApi.TokensAsync(laterBrowser, email);
    }

    [Fact]
    public async Task AChoiceThatIsOldForgedOrForAnotherPasswordReactivatesNothingAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await DeactivatedAsync(api.Registration, email);

        // Expired after five minutes.
        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email);
        var fields = await ChoiceAsync(page);
        api.Registration.Clock.Advance(AccountDeactivationRules.ReactivationChoiceLifetime + TimeSpan.FromSeconds(1));
        using var expired = await AccountDeletionApi.ChooseAsync(browser, fields, "reactivate");
        Assert.NotEqual(HttpStatusCode.Redirect, expired.StatusCode);

        // A made-up choice.
        using var forgedBrowser = api.Browser();
        using var forgedPage = await SignInApi.SignInAsync(forgedBrowser, email);
        var forged = (await ChoiceAsync(forgedPage))
            .Select(field => field.Key == "reactivation"
                ? new KeyValuePair<string, string>("reactivation", DeviceSessions.NewSelectionToken())
                : field);
        using var made = await AccountDeletionApi.ChooseAsync(forgedBrowser, forged, "reactivate");
        Assert.NotEqual(HttpStatusCode.Redirect, made.StatusCode);

        // A choice made before the password changed.
        using var stampBrowser = api.Browser();
        using var stampPage = await SignInApi.SignInAsync(stampBrowser, email);
        var stamped = await ChoiceAsync(stampPage);
        await api.Registration.ExecuteAsync(
            "UPDATE wecan.users SET security_stamp = gen_random_uuid()::text WHERE id = $1", userId);
        using var changed = await AccountDeletionApi.ChooseAsync(stampBrowser, stamped, "reactivate");
        Assert.NotEqual(HttpStatusCode.Redirect, changed.StatusCode);

        Assert.Equal(3, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(0, await ReactivatedEventsAsync(api.Registration, userId));
    }

    [Fact]
    public async Task AForgottenPasswordCanBeResetButOnlyTheChoiceReactivatesAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await DeactivatedAsync(api.Registration, email);
        api.Registration.Clock.Advance(SendQuota.Cooldown);
        using var app = api.Registration.Host.CreateClient();

        var resetId = await PasswordResetApi.StartedAsync(app, email);
        var token = await PasswordResetApi.TokenAsync(app, resetId,
            await PasswordResetApi.EmailedCodeAsync(api.Registration, email));
        using var completed = await PasswordResetApi.CompleteAsync(app, token, "a brand new passphrase for wecan");
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        Assert.Equal(3, await AccountDeletionApi.StatusAsync(api.Registration, userId));

        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email, "a brand new passphrase for wecan");
        await ChoiceAsync(page);
    }

    [Fact]
    public async Task ADeactivatedAccountCanStillAskForDeletionAfterReactivatingAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await DeactivatedAsync(api.Registration, email);

        // Deactivation does not reserve the account's email: it stays the account's, and sign-up refuses it.
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE id = $1 AND email IS NOT NULL", userId));

        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email);
        var fields = await ChoiceAsync(page);
        using var reactivated = await AccountDeletionApi.ChooseAsync(browser, fields, "reactivate");
        Assert.Equal(HttpStatusCode.Redirect, reactivated.StatusCode);

        await AccountDeletionApi.ScheduleAsync(api.Registration, email);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE id = $1 AND status = 4 AND deactivated_at IS NULL", userId));
    }
}
