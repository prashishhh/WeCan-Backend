using System.Net;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.PasswordResetApi;
using static WeCan.Api.IntegrationTests.SessionsApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// CompletePasswordReset end to end, with the token server on, real sign-in and the disposable PostgreSQL cluster:
/// the password changes once and every device is signed out.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CompletePasswordResetTests
{
    private const string WrongPasswordPage =
        "That email or phone number and password don&#x27;t match. Check them and try again.";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        using var firstBrowser = api.Browser();
        var first = await TokensAsync(firstBrowser, email);
        using var secondBrowser = api.Browser();
        var second = await TokensAsync(secondBrowser, email);
        using var client = api.Registration.Host.CreateClient();

        using var started = await StartAsync(client, email.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var body = await RegistrationApi.ReadObjectAsync(started);
        Assert.Equal("email", body["deliveryChannel"]!.GetValue<string>());
        Assert.Equal("verifyOtp", body["nextStep"]!.GetValue<string>());
        Assert.Equal(600, body["otpExpiresInSeconds"]!.GetValue<int>());
        Assert.Equal(60, body["resendAvailableInSeconds"]!.GetValue<int>());
        Assert.DoesNotContain(email.Split('@')[0], body["maskedDestination"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no-store, no-cache", started.Headers.CacheControl?.ToString());

        // The address is matched however it is typed.
        var code = await EmailedCodeAsync(api.Registration, email);
        Assert.Equal(email, api.Registration.Sender.ResetCodes.Single().Email, ignoreCase: true);
        var token = await TokenAsync(client, body["resetId"]!.GetValue<Guid>(), code);

        using var completed = await CompleteAsync(client, token);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        var done = await RegistrationApi.ReadObjectAsync(completed);
        Assert.Equal("passwordChanged", done["status"]!.GetValue<string>());
        Assert.Equal("signIn", done["nextStep"]!.GetValue<string>());

        // Every device is out: access tokens fail at once and refresh tokens no longer work.
        foreach (var device in new[] { first, second })
        {
            using var deviceClient = Device(api, device);
            await AssertUnauthenticatedAsync(await ProfileAsync(deviceClient));
            using var refresher = api.Browser();
            using var refreshed = await RefreshAsync(refresher, device["refresh_token"]!.GetValue<string>());
            Assert.Equal(HttpStatusCode.BadRequest, refreshed.StatusCode);
        }

        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(0, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.openiddict_authorizations
            WHERE subject = $1 AND status = 'valid'
            """, userId.ToString("D")));

        // The old password stops working and the new one signs in.
        using var oldBrowser = api.Browser();
        using var old = await SignInAsync(oldBrowser, email);
        Assert.Equal(HttpStatusCode.OK, old.StatusCode);
        Assert.Contains(WrongPasswordPage, await old.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var newBrowser = api.Browser();
        using var signedIn = await SignInAsync(newBrowser, email, NewPassword);
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);

        // The account holder is told, and the events hold no address.
        Assert.Equal(email, Assert.Single(api.Registration.Sender.PasswordChanged).Email, ignoreCase: true);
        foreach (var type in new[]
                 {
                     LoginEvents.PasswordResetRequested, LoginEvents.PasswordResetVerified,
                     LoginEvents.PasswordResetCompleted, LoginEvents.PasswordChangedNotified
                 })
        {
            Assert.Equal(1, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
                userId, type));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        // A forged or malformed token changes nothing.
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        var hash = await api.Registration.ScalarAsync<string>("SELECT password_hash FROM wecan.users WHERE id = $1",
            userId);
        using var client = api.Registration.Host.CreateClient();
        using var forged = await CompleteAsync(client, PasswordResetRules.GenerateToken());
        await RegistrationApi.AssertProblemAsync(forged, HttpStatusCode.BadRequest, "invalid_or_expired_reset_token");
        using var malformed = await CompleteAsync(client, "not-a-token");
        await RegistrationApi.AssertProblemAsync(malformed, HttpStatusCode.BadRequest,
            "invalid_or_expired_reset_token");
        Assert.Equal(hash, await api.Registration.ScalarAsync<string>(
            "SELECT password_hash FROM wecan.users WHERE id = $1", userId));
        using var browser = api.Browser();
        using var stillOld = await SignInAsync(browser, email);
        Assert.Equal(HttpStatusCode.Redirect, stillOld.StatusCode);
    }

    [Fact]
    public async Task CodesAndTokensExpireAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();

        var resetId = await StartedAsync(client, email);
        var code = await EmailedCodeAsync(api.Registration, email);
        api.Registration.Clock.Advance(PasswordResetRules.CodeLifetime);
        using var expiredCode = await VerifyAsync(client, resetId, code);
        await RegistrationApi.AssertProblemAsync(expiredCode, HttpStatusCode.BadRequest, "invalid_or_expired_code");

        var next = await StartedAsync(client, email);
        var token = await TokenAsync(client, next, await EmailedCodeAsync(api.Registration, email, 2));
        api.Registration.Clock.Advance(PasswordResetRules.TokenLifetime);
        using var expiredToken = await CompleteAsync(client, token);
        await RegistrationApi.AssertProblemAsync(expiredToken, HttpStatusCode.BadRequest,
            "invalid_or_expired_reset_token");
    }

    [Fact]
    public async Task ATokenWorksOnceEvenUnderConcurrencyAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();
        var resetId = await StartedAsync(client, email);
        var token = await TokenAsync(client, resetId, await EmailedCodeAsync(api.Registration, email));

        var attempts = await Task.WhenAll(Enumerable.Range(0, 6).Select(index =>
            CompleteAsync(client, token, $"{NewPassword} number {index}")));

        Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.OK);
        Assert.All(attempts.Where(response => response.StatusCode != HttpStatusCode.OK), response =>
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        foreach (var response in attempts)
        {
            response.Dispose();
        }

        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2
            """, userId, LoginEvents.PasswordResetCompleted));

        // A code also works once.
        using var reused = await VerifyAsync(client, resetId, api.Registration.Sender.ResetCodes.Single().Code);
        await RegistrationApi.AssertProblemAsync(reused, HttpStatusCode.BadRequest, "invalid_or_expired_code");
    }

    [Theory]
    [InlineData("too short", "password_too_short")]
    [InlineData("password", "password_too_short")]
    public async Task ARefusedPasswordChangesNothingAndKeepsTheTokenAsync(string password, string problem)
    {
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        using var browser = api.Browser();
        var device = await TokensAsync(browser, email);
        using var client = api.Registration.Host.CreateClient();
        var token = await TokenAsync(client, await StartedAsync(client, email),
            await EmailedCodeAsync(api.Registration, email));

        using var refused = await CompleteAsync(client, token, password);

        await RegistrationApi.AssertProblemAsync(refused, HttpStatusCode.BadRequest, problem);
        using var deviceClient = Device(api, device);
        using var stillIn = await ProfileAsync(deviceClient);
        Assert.Equal(HttpStatusCode.OK, stillIn.StatusCode);
        using var accepted = await CompleteAsync(client, token);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, LoginEvents.PasswordResetCompleted));
    }

    [Fact]
    public async Task ABlockedPasswordIsRefusedAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();
        var token = await TokenAsync(client, await StartedAsync(client, email),
            await EmailedCodeAsync(api.Registration, email));

        using var blocked = await CompleteAsync(client, token, "synthetic blocked value");

        await RegistrationApi.AssertProblemAsync(blocked, HttpStatusCode.BadRequest, "password_blocked");
    }

    [Fact]
    public async Task AResetClearsTheSignInLimitForTheAddressAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await AccountAsync(api);
        using var browser = api.Browser();
        for (var attempt = 0; attempt < LoginLimits.AttemptsPerEmail; attempt++)
        {
            using var wrong = await SignInAsync(browser, email, "not the right password at all");
            Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        }

        using var limited = await SignInAsync(browser, email, NewPassword);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);

        using var client = api.Registration.Host.CreateClient();
        var token = await TokenAsync(client, await StartedAsync(client, email),
            await EmailedCodeAsync(api.Registration, email));
        using var completed = await CompleteAsync(client, token);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        using var signedIn = await SignInAsync(browser, email, NewPassword);
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
    }

    [Fact]
    public async Task ADeviceChoiceOfferedBeforeAResetCannotSignInAfterItAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        for (var device = 0; device < DeviceSessions.MaxActive; device++)
        {
            using var browser = api.Browser();
            await TokensAsync(browser, email);
        }

        // The old password is accepted and a device choice offered, then the password is reset.
        using var sixth = api.Browser();
        using var full = await SignInAsync(sixth, email);
        var html = await full.Content.ReadAsStringAsync();
        var choice = DeviceChoices(html)[0];
        using var client = api.Registration.Host.CreateClient();
        var token = await TokenAsync(client, await StartedAsync(client, email),
            await EmailedCodeAsync(api.Registration, email));
        using var completed = await CompleteAsync(client, token);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        using var chosen = await PostAsync(sixth, [.. HiddenFields(html), new("action", "replace"),
            new("session", choice.ToString("D"))]);

        Assert.Null(chosen.Headers.Location);
        Assert.Contains(WrongPasswordPage, await chosen.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
    }

    [Fact]
    public async Task PhoneAccountsGetTheirCodeOnWhatsAppAsync()
    {
        await using var api = new SignInApi();
        var (phone, userId) = await PhoneAccountAsync(api);
        using var client = api.Registration.Host.CreateClient();
        var before = api.Registration.PhoneSender.Sent.Count(sent => sent.Number == phone);

        using var started = await StartAsync(client, phone.Insert(4, " "));
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var body = await RegistrationApi.ReadObjectAsync(started);
        Assert.Equal("whatsapp", body["deliveryChannel"]!.GetValue<string>());
        var code = await WhatsAppCodeAsync(api.Registration, phone, before);
        var token = await TokenAsync(client, body["resetId"]!.GetValue<Guid>(), code);
        using var completed = await CompleteAsync(client, token);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        // A phone account has no email address to tell.
        Assert.Empty(api.Registration.Sender.PasswordChanged);
        using var browser = api.Browser();
        using var signedIn = await SignInAsync(browser, phone, NewPassword);
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, LoginEvents.PasswordResetCompleted));
    }
}
