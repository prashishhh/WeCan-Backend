using System.Net;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.SessionConfirmationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// StartSessionConfirmation: the value with which a signed-in device opens the page to confirm its person.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class StartSessionConfirmationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var now = api.Registration.Clock.GetUtcNow();

        using var response = await StartAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal(["confirmation", "expiresAt"], body.Select(member => member.Key).Order());
        Assert.Equal(now + SessionConfirmationRules.ConfirmationLifetime,
            body["expiresAt"]!.GetValue<DateTimeOffset>(), TimeSpan.FromMilliseconds(1));
        var first = body["confirmation"]!.GetValue<string>();
        Assert.True(ExternalSignInRules.IsWellFormedSecret(first));

        // A newer one replaces it, and starting one confirms nothing.
        var second = await StartedAsync(client);
        using var replaced = await browser.GetAsync(TokenServerHost.AuthorizeUri(Request(first)));
        AssertReturnedError(replaced, "invalid_request");
        await OpenAsync(browser, second);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.session_confirmations c JOIN wecan.user_sessions s ON s.id = c.session_id
            WHERE s.user_id = $1 AND c.used_at IS NULL AND s.confirmed_at IS NULL
            """, userId));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();

        // No token, or a WeCan token without the scope.
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await StartAsync(anonymous);
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);
        using var reader = SessionsApi.Device(api, await SignInApi.TokensAsync(browser, email));
        using var unscoped = await StartAsync(reader);
        await RegistrationApi.AssertProblemAsync(unscoped, HttpStatusCode.Forbidden, "forbidden");

        // A suspended account.
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
        using var suspended = await StartAsync(client);
        await RegistrationApi.AssertProblemAsync(suspended, HttpStatusCode.Forbidden, "forbidden");

        Assert.Equal(0, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.session_confirmations c JOIN wecan.user_sessions s ON s.id = c.session_id
            WHERE s.user_id = $1
            """, userId));
    }

    [Fact]
    public async Task ManyRequestsInAMinuteAreLimitedAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        for (var request = 0; request < WeCan.Api.Common.RateLimits.SessionConfirmationsPerAccountPerMinute; request++)
        {
            await StartedAsync(client);
        }

        using var limited = await StartAsync(client);

        await RegistrationApi.AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
    }
}
