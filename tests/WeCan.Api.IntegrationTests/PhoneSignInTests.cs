using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Phone sign-in (step 3C): the same sign-in page, password and limits as email, keyed by the verified number.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PhoneSignInTests
{
    private const string WrongPassword = "not the right password at all";
    private const string PageMessage =
        "That email or phone number and password don&#x27;t match. Check them and try again.";

    [Fact]
    public async Task VerifiedNumberAndPasswordSignInAsync()
    {
        await using var api = new SignInApi();
        var (phone, userId) = await api.RegisterByPhoneAsync();
        using var browser = api.Browser();

        // Any spelling of the number works, as sign-up stores one E.164 form for all of them.
        using var response = await SignInAsync(browser, $"{phone[..4]} {phone[4..7]}-{phone[7..10]}-{phone[10..]}");
        var returned = ReturnParameters(response);
        Assert.False(returned.ContainsKey("error"));
        using var redeemed = await RedeemAsync(browser, returned["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var tokens = System.Text.Json.Nodes.JsonNode.Parse(await redeemed.Content.ReadAsStringAsync())!;
        var access = tokens["access_token"]!.GetValue<string>();
        Assert.Equal(userId.ToString("D"), Segment(access, 1)["sub"]!.GetValue<string>());
        Assert.Null(Segment(access, 1)["phone_number"]);

        // The token works on the profile like any other WeCan token.
        using var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var me = await client.GetAsync(new Uri("/api/v1/users/me", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        // A phone-only account has no address for the new-device email, and nothing else is sent.
        Assert.Empty(api.Registration.Sender.NewDevices);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'login.succeeded'
            """, userId));
    }

    [Fact]
    public async Task WrongPasswordAndUnknownNumberGiveIdenticalPagesAsync()
    {
        await using var api = new SignInApi();
        var (phone, _) = await api.RegisterByPhoneAsync();
        var unknown = RegistrationApi.NewPhone();
        using var browser = api.Browser();

        using var wrong = await SignInAsync(browser, phone, WrongPassword);
        using var missing = await SignInAsync(browser, unknown, StrongPassword);

        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
        var wrongHtml = await wrong.Content.ReadAsStringAsync();
        Assert.Contains(PageMessage, wrongHtml, StringComparison.Ordinal);
        // The page writes the number back HTML-encoded, so its digits are compared without the plus sign.
        Assert.Equal(WithoutToken(wrongHtml).Replace(phone[1..], "NUMBER", StringComparison.Ordinal),
            WithoutToken(await missing.Content.ReadAsStringAsync())
                .Replace(unknown[1..], "NUMBER", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("9841234567")]
    [InlineData("+977 1 4123456")]
    [InlineData("+977 984 CALL NOW")]
    public async Task UnusableNumberGetsTheSamePageAsync(string login)
    {
        await using var api = new SignInApi();
        using var browser = api.Browser();
        using var response = await SignInAsync(browser, login);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(PageMessage, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NumberLimitCountsEverySpellingAndStopsEvenTheRightPasswordAsync()
    {
        await using var api = new SignInApi();
        var (phone, _) = await api.RegisterByPhoneAsync();
        using var browser = api.Browser();

        // Ten wrong attempts in alternating spellings share one count. The eleventh waits, even when right.
        for (var attempt = 1; attempt <= LoginLimits.AttemptsPerPhone; attempt++)
        {
            using var wrong = await SignInAsync(browser, attempt % 2 == 0 ? phone : phone[..4] + " " + phone[4..],
                WrongPassword);
            Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        }

        using var limited = await SignInAsync(browser, phone);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Null(limited.Headers.Location);
        Assert.InRange(limited.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 15 * 60);
    }

    [Fact]
    public async Task SignInPageFillsInAPhoneHintAsync()
    {
        await using var host = TokenServerHost.Create();
        using var browser = TokenServerHost.Client(host);
        using var response = await browser.GetAsync(TokenServerHost.AuthorizeUri(("login_hint", "+977 984-123-4567")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("value=\"&#x2B;9779841234567\"", await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task NumberAndPasswordNeverReachLogsAsync()
    {
        await using var api = new SignInApi();
        var (phone, _) = await api.RegisterByPhoneAsync();
        var logs = new GlobalExceptionHandlerTests.CapturedLogs();
        await using var logged = api.Registration.Host.WithWebHostBuilder(builder => builder.ConfigureLogging(logging =>
            logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs)));
        using var browser = TokenServerHost.Client(logged);

        using var wrong = await SignInAsync(browser, phone, WrongPassword);
        using var right = await SignInAsync(browser, phone);
        using var redeemed = await RedeemAsync(browser, ReturnParameters(right)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);

        Assert.NotEmpty(logs.Entries);
        foreach (var secret in new[] { WrongPassword, StrongPassword, phone[4..], TokenServerHost.Verifier })
        {
            Assert.DoesNotContain(logs.Entries, entry => entry.Text.Contains(secret, StringComparison.Ordinal));
        }
    }
}
