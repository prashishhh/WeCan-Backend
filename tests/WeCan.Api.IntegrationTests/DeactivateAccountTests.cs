using System.Net;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountDeactivationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// DeactivateAccount: hiding the caller's own account until they sign in again, only from a session that signed in
/// moments ago, and signing out every device at once.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeactivateAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var otherBrowser = api.Browser();
        var other = await SignInApi.TokensAsync(otherBrowser, email);
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var now = api.Registration.Clock.GetUtcNow();

        using var response = await DeactivateAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE id = $1 AND status = 3 AND deactivated_at = $2", userId, now));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.Deactivated));
        Assert.Contains(api.Registration.Sender.DeactivationNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase)
            && notice.Notice == DeactivationNotice.Deactivated);

        // Every device, this one included, is signed out at once.
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        using var me = await SessionsApi.ProfileAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        using var refreshed = await SignInApi.RefreshAsync(otherBrowser, other["refresh_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, refreshed.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();

        // No token.
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await DeactivateAsync(anonymous);
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        // A WeCan token without the scope, including one that may delete the account.
        using var browser = api.Browser();
        using var reader = AccountDeletionApi.Client(api.Registration,
            await TokensAsync(browser, email, AccountDeletionApi.Scope));
        using var unscoped = await DeactivateAsync(reader);
        Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);

        // A session that signed in more than ten minutes ago must sign in again first.
        using var stale = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        api.Registration.Clock.Advance(AccountDeactivationRules.RecentSignIn + TimeSpan.FromSeconds(1));
        using var old = await DeactivateAsync(stale);
        Assert.Equal(HttpStatusCode.Forbidden, old.StatusCode);
        Assert.Equal("recent_sign_in_required", await ProviderLinkApi.CodeAsync(old));

        // A suspended account cannot deactivate itself to escape the suspension.
        using var fresh = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
        using var suspended = await DeactivateAsync(fresh);
        Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);
        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", userId);

        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.Deactivated));
        Assert.DoesNotContain(api.Registration.Sender.DeactivationNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase));
        using var me = await SessionsApi.ProfileAsync(fresh);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }
}
