using System.Net;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountDeletionApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// RequestAccountDeletion: scheduling the deletion of the caller's own account, only from a session that signed in
/// moments ago, and signing out every device at once.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RequestAccountDeletionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var otherBrowser = api.Browser();
        var other = await SignInApi.TokensAsync(otherBrowser, email);
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);
        using var client = Client(api.Registration, tokens);
        var now = api.Registration.Clock.GetUtcNow();

        using var response = await RequestAsync(client);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        var body = await RegistrationApi.ReadObjectAsync(response);
        var deletesAt = AccountDeletionRules.DueAt(now);
        Assert.Equal(deletesAt, body["deletesAt"]!.GetValue<DateTimeOffset>());
        Assert.Null(body["appleAccess"]);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users
            WHERE id = $1 AND status = 4 AND deletion_requested_at = $2 AND deletion_due_at = $3
            """, userId, now, deletesAt));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.DeletionRequested));
        Assert.Contains(api.Registration.Sender.DeletionNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase)
            && notice.Notice == Application.Features.Users.AccountDeletion.DeletionNotice.Requested
            && notice.DeletesAt == deletesAt);

        // Every device, this one included, is signed out at once: neither token nor refresh token works.
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        using var me = await SessionsApi.ProfileAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        using var refreshed = await SignInApi.RefreshAsync(otherBrowser, other["refresh_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, refreshed.StatusCode);

        // A second request finds no live session to ask from.
        using var again = await RequestAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();

        // No token.
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await RequestAsync(anonymous);
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        // A WeCan token without the scope.
        using var browser = api.Browser();
        using var reader = Client(api.Registration, await TokensAsync(browser, email, "profile:read offline_access"));
        using var unscoped = await RequestAsync(reader);
        Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);

        // A session that signed in more than ten minutes ago must sign in again first, although its access token is
        // still valid.
        using var stale = Client(api.Registration, await TokensAsync(browser, email));
        api.Registration.Clock.Advance(AccountDeletionRules.RecentSignIn + TimeSpan.FromSeconds(1));
        using var old = await RequestAsync(stale);
        Assert.Equal(HttpStatusCode.Forbidden, old.StatusCode);
        Assert.Equal("recent_sign_in_required", await ProviderLinkApi.CodeAsync(old));

        // A suspended account cannot ask, although its token was issued before the suspension.
        using var fresh = Client(api.Registration, await TokensAsync(browser, email));
        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
        using var suspended = await RequestAsync(fresh);
        Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);
        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", userId);

        // Nothing was scheduled, nobody was signed out and no notice was sent.
        Assert.Equal(1, await StatusAsync(api.Registration, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.DeletionRequested));
        Assert.DoesNotContain(api.Registration.Sender.DeletionNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase));
        using var me = await SessionsApi.ProfileAsync(fresh);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }
}
