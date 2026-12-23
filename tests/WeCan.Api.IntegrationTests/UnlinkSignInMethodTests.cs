using System.Net;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.ProviderLinkApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// UnlinkSignInMethod: removing Google from the caller's own account, only from a session that signed in moments ago,
/// and never the account's last way to sign in.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UnlinkSignInMethodTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId, person) = await LinkedAccountAsync(api);
        using var client = await ManagerAsync(api, email);

        using var response = await client.DeleteAsync(new Uri($"{Route}/google", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE user_id = $1", userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, LoginEvents.ProviderUnlinked));
        Assert.Contains(api.Registration.Sender.SignInMethodChanges, change =>
            string.Equals(change.Email, email, StringComparison.OrdinalIgnoreCase) && change.Provider == "Google"
            && !change.Linked);

        // The device stays signed in.
        using var me = await client.GetAsync(new Uri("/api/v1/users/me", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        // Google no longer signs in to the account: its address is in use again, so the link is offered again.
        using var browser = api.Browser();
        await OfferAsync(api, browser, person);

        // Removing it again finds nothing.
        using var again = await client.DeleteAsync(new Uri($"{Route}/google", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId, _) = await LinkedAccountAsync(api);

        // No token, or a WeCan token without the scope.
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await anonymous.DeleteAsync(new Uri($"{Route}/google", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var reader = await ManagerAsync(api, email, "profile:read offline_access");
        using var unscoped = await reader.DeleteAsync(new Uri($"{Route}/google", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);

        // A provider that is not linked, or not a provider at all.
        using var manager = await ManagerAsync(api, email);
        foreach (var name in new[] { "apple", "facebook", "Google" })
        {
            using var missing = await manager.DeleteAsync(new Uri($"{Route}/{name}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        // A session that signed in more than ten minutes ago must sign in again first, although its access token is
        // still valid.
        api.Registration.Clock.Advance(SignInMethodRules.RecentSignIn + TimeSpan.FromSeconds(1));
        using var fresh = await ManagerAsync(api, email);
        api.Registration.Clock.Advance(SignInMethodRules.RecentSignIn + TimeSpan.FromSeconds(1));
        using var stale = await fresh.DeleteAsync(new Uri($"{Route}/google", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        Assert.Equal("recent_sign_in_required", await CodeAsync(stale));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE user_id = $1", userId));

        // An account whose only way to sign in is Google keeps it.
        var googleOnly = GoogleSignInApi.NewPerson();
        var googleUser = await api.SignUpAsync(googleOnly);
        using var googleClient = await GoogleManagerAsync(api, googleOnly);
        using var last = await googleClient.DeleteAsync(new Uri($"{Route}/google", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Conflict, last.StatusCode);
        Assert.Equal("last_sign_in_method", await CodeAsync(last));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE user_id = $1", googleUser));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id IN ($1, $2) AND event_type = $3",
            userId, googleUser, LoginEvents.ProviderUnlinked));
    }

    // Signs in with Google, asking for the scope, and returns a client that sends the access token.
    private static async Task<HttpClient> GoogleManagerAsync(GoogleSignInApi api, FakeGoogle.Person person)
    {
        using var browser = api.Browser();
        using var signedIn = await api.SignInAsync(browser, person,
            ("scope", "profile:read sign-in-methods:manage offline_access"));
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            (await RegistrationApi.ReadObjectAsync(redeemed))["access_token"]!.GetValue<string>());
        return client;
    }
}
