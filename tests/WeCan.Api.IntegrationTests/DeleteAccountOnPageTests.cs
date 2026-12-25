using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeleteAccountOnPage: anybody who proves who they are deletes their account without the app.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeleteAccountOnPageTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (email, userId) = await api.RegisterAsync();
        await BannedAsync(manager, userId);
        using var browser = api.Browser();
        await AppealedAsync(browser, email, "Please look again.");

        using var deleted = await SubmitAsync(browser, await ProvenAsync(browser, email), Deletion, ("confirm", "yes"));

        Assert.Contains("Your account will be deleted", await HtmlAsync(deleted), StringComparison.Ordinal);
        Assert.Equal(4, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Contains(api.Registration.Sender.DeletionNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase));

        // The page and the sign-in page show the date, and neither gives the app back.
        var html = await ProvenAsync(browser, email);
        Assert.True(Offers(html, Cancellation));
        Assert.False(Offers(html, Deletion));
        Assert.Contains("This account is banned", html, StringComparison.Ordinal);

        api.Registration.Clock.Advance(Domain.Features.Users.AccountDeletionRules.RecoveryWindow
            + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(api.Registration);
        Assert.Equal(5, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(0, await OwnerScalarAsync<long>("""
            SELECT (SELECT count(*) FROM wecan.account_page_visits WHERE user_id = $1)
                 + (SELECT count(*) FROM wecan.appeals WHERE user_id = $1)
            """, userId));
        using var gone = await ProveAsync(browser, email);
        Assert.Contains("We found no account", await HtmlAsync(gone), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var html = await ProvenAsync(browser, email);
        await AssertProofNeededAsync(browser, html, Deletion, ("confirm", "yes"));

        using var unsure = await SubmitAsync(browser, html, Deletion);
        var again = await HtmlAsync(unsure, HttpStatusCode.BadRequest);
        Assert.Contains("Tick the box", again, StringComparison.Ordinal);
        using (var used = await SubmitAsync(browser, html, Deletion, ("confirm", "yes")))
        {
            await ExpiredAsync(used);
        }

        // After 15 minutes the person proves again who they are.
        api.Registration.Clock.Advance(TimeSpan.FromMinutes(15));
        using (var late = await SubmitAsync(browser, again, Deletion, ("confirm", "yes")))
        {
            await ExpiredAsync(late);
        }

        // A new password ends what the old one opened.
        html = await ProvenAsync(browser, email);
        await OwnerAsync("UPDATE wecan.users SET security_stamp = 'changed' WHERE id = $1", userId);
        using (var stale = await SubmitAsync(browser, html, Deletion, ("confirm", "yes")))
        {
            await ExpiredAsync(stale);
        }

        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, userId));
    }

    [Fact]
    public async Task ADeactivatedPersonDeletesTheAccountTooAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await OwnerAsync("UPDATE wecan.users SET status = 3, deactivated_at = $2 WHERE id = $1", userId,
            api.Registration.Clock.GetUtcNow());
        using var browser = api.Browser();

        using var deleted = await SubmitAsync(browser, await ProvenAsync(browser, email), Deletion, ("confirm", "yes"));

        await HtmlAsync(deleted);
        Assert.Equal(4, await AccountDeletionApi.StatusAsync(api.Registration, userId));
    }
}
