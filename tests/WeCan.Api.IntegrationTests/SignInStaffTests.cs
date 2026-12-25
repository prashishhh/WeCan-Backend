using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SignInStaff: the three parts together, one answer for every mistake, and limits on attempts.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SignInStaffTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (id, email, token) = await InvitedAsync(api, StaffRole.Staff);
        using var browser = Browser(api);
        var secret = await SetUpAsync(api, browser, token);
        api.Registration.Clock.Advance(NextCode);

        // The address is matched in any letter case, and a code may be typed with the space that apps show.
        var code = Code(api, secret);
        using var response = await SignInAsync(browser, email.ToUpperInvariant(), $"{code[..3]} {code[3..]}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var session = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal(["expiresAt", "token"], session.Select(member => member.Key).Order());
        Assert.Equal(api.Registration.Clock.GetUtcNow() + TimeSpan.FromHours(8),
            session["expiresAt"]!.GetValue<DateTimeOffset>());

        // The bearer itself is never stored, and the sign-in is on record.
        var bearer = session["token"]!.GetValue<string>();
        Assert.Equal(43, bearer.Length);
        Assert.Equal([4, 5], (await ActionsAsync(id)).Select(action => (int)action.Kind));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        using var browser = Browser(api);
        var used = Code(api, member.Secret);
        await WrongAsync(member.Email, used);
        api.Registration.Clock.Advance(NextCode);
        var code = Code(api, member.Secret);
        await WrongAsync(member.Email, code, "A wrong password 2027!");
        await WrongAsync(member.Email, "000000");
        await WrongAsync(NewStaffAddress(), code);
        await WrongAsync("not an address", code);
        await WrongAsync(member.Email, "");

        // An app account is never a staff account, whatever the code.
        var (appEmail, _) = await api.RegisterAsync();
        await WrongAsync(appEmail, code);

        // An unknown field is refused instead of ignored.
        using var extra = await PostAsync(browser, Sessions, new JsonObject
        {
            ["email"] = member.Email,
            ["password"] = StrongPassword,
            ["code"] = code,
            ["role"] = "manager"
        });
        await AssertProblemAsync(extra, HttpStatusCode.BadRequest, "invalid_input");

        // The right parts still work after all of that.
        using var right = await SignInAsync(browser, member.Email, code);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);

        async Task WrongAsync(string email, string wrongCode, string password = StrongPassword)
        {
            using var refused = await SignInAsync(browser, email, wrongCode, password);
            await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "invalid_credentials");
        }
    }

    [Fact]
    public async Task InvitedAndClosedAccountsCannotSignInAsync()
    {
        await using var api = new SignInApi();
        var (_, invited, _) = await InvitedAsync(api, StaffRole.Staff);
        using var member = await StaffAsync(api);
        using var manager = await ManagerAsync(api);
        using (var closed = await PostAsync(manager.Client, $"{Members}/{member.Id}/closure", Reason("Left the team")))
        {
            Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        }

        api.Registration.Clock.Advance(NextCode);
        using var browser = Browser(api);
        foreach (var email in new[] { invited, member.Email })
        {
            using var refused = await SignInAsync(browser, email, Code(api, member.Secret));
            await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "invalid_credentials");
        }
    }

    [Fact]
    public async Task AttemptsForOneAddressAreLimitedOnEveryServerAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        for (var attempt = 0; attempt < StaffRules.AttemptsPerEmail - 1; attempt++)
        {
            // Another network and another server each time: the count follows the staff address.
            await using var other = new SignInApi();
            using var browser = Browser(other);
            using var refused = await SignInAsync(browser, member.Email, "123456", "A wrong password 2027!");
            await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        api.Registration.Clock.Advance(NextCode);
        using var owner = Browser(api);
        using var limited = await SignInAsync(owner, member.Email, Code(api, member.Secret));
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(limited.Headers.RetryAfter);
    }

    [Fact]
    public async Task OneCodeStartsOneSessionAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        api.Registration.Clock.Advance(NextCode);
        var code = Code(api, member.Secret);
        using var browser = Browser(api);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SignInAsync(browser, member.Email, code)));
        Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.OK);
        foreach (var response in attempts)
        {
            response.Dispose();
        }
    }
}
