using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Login.Cleanup;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Device sessions (step 2C): one session per sign-in, the five-device limit with the choice of a device to sign out,
/// and the checks on every code and refresh, through the real pipeline on the disposable database.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeviceSessionTests
{
    private const string IPhone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15";

    [Fact]
    public async Task SignInStartsALinkedSessionAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        browser.DefaultRequestHeaders.UserAgent.ParseAdd(IPhone);

        var tokens = await TokensAsync(browser, email);

        var sessionId = Guid.Parse(Segment(tokens["access_token"]!.GetValue<string>(), 1)["sid"]!.GetValue<string>());
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.user_sessions s
            JOIN wecan.openiddict_authorizations a ON a.id = s.authorization_id
            WHERE s.id = $1 AND s.user_id = $2 AND s.device_label = 'iPhone' AND s.revoked_at IS NULL
              AND s.expires_at = s.created_at + interval '90 days' AND a.subject = $2::text AND a.status = 'valid'
            """, sessionId, userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'session.started'",
            userId));
        // The session row holds no token material: only the authorization identifier links it to the tokens.
        Assert.DoesNotContain(tokens["refresh_token"]!.GetValue<string>()[..20], await api.Registration.ScalarAsync<string>(
            "SELECT row_to_json(s)::text FROM wecan.user_sessions s WHERE id = $1", sessionId), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SixthDeviceSignsOneOutToComeInAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        var devices = new List<JsonObject>();
        for (var device = 0; device < DeviceSessions.MaxActive; device++)
        {
            using var browser = api.Browser();
            devices.Add(await TokensAsync(browser, email));
            api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        using var sixth = api.Browser();
        using var full = await SignInAsync(sixth, email);

        // No code and no new session: the page offers the five devices, least recently used first.
        Assert.Equal(HttpStatusCode.OK, full.StatusCode);
        Assert.Null(full.Headers.Location);
        var html = await full.Content.ReadAsStringAsync();
        Assert.Contains("Too many devices", html, StringComparison.Ordinal);
        var choices = DeviceChoices(html);
        Assert.Equal(DeviceSessions.MaxActive, choices.Count);
        Assert.Equal(SessionOf(devices[0]), choices[0]);
        Assert.Equal(DeviceSessions.MaxActive, await LiveAsync(api, userId));

        var hidden = HiddenFields(html);
        using var chosen = await PostAsync(sixth, [.. hidden, new("action", "replace"),
            new("session", choices[0].ToString("D"))]);

        // The chosen device is signed out and its refresh token stops working; the new device is in.
        var tokens = await RedeemReturnedAsync(sixth, chosen);
        Assert.NotEqual(SessionOf(devices[0]), SessionOf(tokens));
        Assert.Equal(DeviceSessions.MaxActive, await LiveAsync(api, userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE id = $1 AND revoked_at IS NOT NULL", choices[0]));
        using var signedOut = api.Browser();
        using var refused = await RefreshAsync(signedOut, devices[0]["refresh_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        using var stillIn = await RefreshAsync(signedOut, devices[1]["refresh_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, stillIn.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'session.replaced'",
            userId));

        // The choice works once, even for another device.
        using var replayed = await PostAsync(sixth, [.. hidden, new("action", "replace"),
            new("session", choices[1].ToString("D"))]);
        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);
        Assert.Contains("That choice expired or was already used.", await replayed.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE id = $1 AND revoked_at IS NOT NULL", choices[1]));
    }

    [Fact]
    public async Task CancellingTheChoiceChangesNothingAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await FillAsync(api, email);
        using var sixth = api.Browser();
        using var full = await SignInAsync(sixth, email);
        var hidden = HiddenFields(await full.Content.ReadAsStringAsync());

        using var cancelled = await PostAsync(sixth, [.. hidden, new("action", "cancel")]);

        var returned = ReturnParameters(cancelled);
        Assert.Equal("access_denied", returned["error"]);
        Assert.False(returned.ContainsKey("code"));
        Assert.Equal(DeviceSessions.MaxActive, await LiveAsync(api, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NOT NULL", userId));
    }

    [Fact]
    public async Task ChoiceCannotSignOutAnotherAccountsDeviceAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        var (victimEmail, victimId) = await api.RegisterAsync();
        using var victimBrowser = api.Browser();
        var victim = await TokensAsync(victimBrowser, victimEmail);
        await FillAsync(api, email);
        using var sixth = api.Browser();
        using var full = await SignInAsync(sixth, email);
        var hidden = HiddenFields(await full.Content.ReadAsStringAsync());

        using var forged = await PostAsync(sixth, [.. hidden, new("action", "replace"),
            new("session", SessionOf(victim).ToString("D"))]);

        // The other account's session is untouched. The full account is offered a fresh choice instead.
        Assert.Equal(HttpStatusCode.OK, forged.StatusCode);
        Assert.Contains("Too many devices", await forged.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(1, await LiveAsync(api, victimId));
        Assert.Equal(DeviceSessions.MaxActive, await LiveAsync(api, userId));
    }

    [Fact]
    public async Task ConcurrentSignInsNeverPassTheLimitAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        for (var device = 0; device < 3; device++)
        {
            using var browser = api.Browser();
            await TokensAsync(browser, email);
        }

        var browsers = Enumerable.Range(0, 6).Select(_ => api.Browser()).ToArray();
        try
        {
            var forms = await Task.WhenAll(browsers.Select(browser => OpenAsync(browser)));
            var responses = await Task.WhenAll(browsers.Select((browser, index) =>
                SubmitAsync(browser, forms[index], email, StrongPassword)));

            Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.Redirect));
            Assert.Equal(4, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
        finally
        {
            foreach (var browser in browsers)
            {
                browser.Dispose();
            }
        }

        Assert.Equal(DeviceSessions.MaxActive, await LiveAsync(api, userId));
    }

    [Fact]
    public async Task RefreshStopsWhenTheAccountIsSuspendedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);

        await OwnerExecuteAsync($"UPDATE wecan.users SET status = 2 WHERE id = '{userId:D}'");
        using var refused = await RefreshAsync(browser, tokens["refresh_token"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("invalid_grant", JsonNode.Parse(await refused.Content.ReadAsStringAsync())!["error"]!
            .GetValue<string>());
    }

    [Fact]
    public async Task SessionEndsAfterNinetyDaysHoweverOftenItIsUsedAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        var refresh = (await TokensAsync(browser, email))["refresh_token"]!.GetValue<string>();

        // Used every 20 days, the session keeps going until its 90th day.
        for (var day = 20; day <= 80; day += 20)
        {
            api.Registration.Clock.Advance(TimeSpan.FromDays(20));
            using var refreshed = await RefreshAsync(browser, refresh);
            Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
            refresh = JsonNode.Parse(await refreshed.Content.ReadAsStringAsync())!["refresh_token"]!
                .GetValue<string>();
        }

        // On day 80 the new refresh token lives only 10 more days, not 30.
        api.Registration.Clock.Advance(TimeSpan.FromDays(10) + TimeSpan.FromMinutes(1));
        using var ended = await RefreshAsync(browser, refresh);
        Assert.Equal(HttpStatusCode.BadRequest, ended.StatusCode);
    }

    [Fact]
    public async Task UnusedSessionEndsAfterThirtyDaysAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var refresh = (await TokensAsync(browser, email))["refresh_token"]!.GetValue<string>();

        api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        using var ended = await RefreshAsync(browser, refresh);

        Assert.Equal(HttpStatusCode.BadRequest, ended.StatusCode);
        // An idle session no longer takes a device slot.
        Assert.Equal(0, await LiveAsync(api, userId));
    }

    [Fact]
    public async Task CleanupRemovesOnlyEndedSessionsAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await FillAsync(api, email);
        using var sixth = api.Browser();
        using var full = await SignInAsync(sixth, email);
        var html = await full.Content.ReadAsStringAsync();
        var ended = DeviceChoices(html)[0];
        using var chosen = await PostAsync(sixth, [.. HiddenFields(html), new("action", "replace"),
            new("session", ended.ToString("D"))]);
        Assert.Equal(HttpStatusCode.Redirect, chosen.StatusCode);

        // Within the retention period nothing goes; afterwards only the ended session does.
        await PurgeAsync(api);
        Assert.Equal(1, await api.Registration.CountAsync("SELECT count(*) FROM wecan.user_sessions WHERE id = $1", ended));
        api.Registration.Clock.Advance(DeviceSessions.RetentionAfterEnd + TimeSpan.FromMinutes(1));
        await PurgeAsync(api);

        Assert.Equal(0, await api.Registration.CountAsync("SELECT count(*) FROM wecan.user_sessions WHERE id = $1", ended));
        Assert.Equal(DeviceSessions.MaxActive, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.session_selections WHERE user_id = $1", userId));
    }

    private static async Task FillAsync(SignInApi api, string email)
    {
        for (var device = 0; device < DeviceSessions.MaxActive; device++)
        {
            using var browser = api.Browser();
            await TokensAsync(browser, email);
        }
    }

    private static async Task PurgeAsync(SignInApi api)
    {
        await using var scope = api.Registration.Host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISessionCleanup>().PurgeAsync(CancellationToken.None);
    }

    private static async Task<JsonObject> RedeemReturnedAsync(HttpClient browser, HttpResponseMessage response)
    {
        using var redeemed = await RedeemAsync(browser, ReturnParameters(response)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        return JsonNode.Parse(await redeemed.Content.ReadAsStringAsync())!.AsObject();
    }

    private static Guid SessionOf(JsonObject tokens) =>
        Guid.Parse(Segment(tokens["access_token"]!.GetValue<string>(), 1)["sid"]!.GetValue<string>());

    // Live as the limit counts them: not signed out, under 90 days, used within 30 days, with a valid authorization.
    private static Task<long> LiveAsync(SignInApi api, Guid userId) => api.Registration.CountAsync("""
        SELECT count(*) FROM wecan.user_sessions s JOIN wecan.openiddict_authorizations a ON a.id = s.authorization_id
        WHERE s.user_id = $1 AND s.revoked_at IS NULL AND a.status = 'valid'
          AND s.expires_at > $2 AND s.last_seen_at > $2 - interval '30 days'
        """, userId, api.Registration.Clock.GetUtcNow());
}
