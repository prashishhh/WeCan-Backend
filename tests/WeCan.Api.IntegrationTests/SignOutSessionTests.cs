using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.SessionsApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SignOutSession: <c>DELETE /api/v1/sessions/{id}</c>, one device of the caller's own account.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SignOutSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var phoneBrowser = api.Browser();
        var phone = await ManagerTokensAsync(phoneBrowser, email);
        using var laptopBrowser = api.Browser();
        var laptop = await ManagerTokensAsync(laptopBrowser, email);
        using var phoneClient = Device(api, phone);
        using var laptopClient = Device(api, laptop);

        using var response = await SignOutAsync(phoneClient, Session(laptop).ToString("D"));

        // The laptop stops on its next request and cannot refresh; the phone carries on.
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await AssertUnauthenticatedAsync(await ProfileAsync(laptopClient));
        using var refresh = await RefreshAsync(laptopBrowser, laptop["refresh_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
        using var still = await ProfileAsync(phoneClient);
        Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'session.signed_out'",
            userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.openiddict_tokens t JOIN wecan.user_sessions s ON s.authorization_id = t.authorization_id WHERE s.id = $1 AND t.status = 'valid'",
            Session(laptop)));

        // Signing it out again finds nothing.
        using var again = await SignOutAsync(phoneClient, Session(laptop).ToString("D"));
        await RegistrationApi.AssertProblemAsync(again, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task ConcurrentSignOutsEndTheSessionOnceAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var first = api.Browser();
        var keeper = await ManagerTokensAsync(first, email);
        using var second = api.Browser();
        var target = await ManagerTokensAsync(second, email);
        using var clientA = Device(api, keeper);
        using var clientB = Device(api, keeper);

        var responses = await Task.WhenAll(SignOutAsync(clientA, Session(target).ToString("D")),
            SignOutAsync(clientB, Session(target).ToString("D")));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NotFound],
            responses.Select(response => response.StatusCode).Order());
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'session.signed_out'",
            userId));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Theory]
    [InlineData("other-account", 404)]
    [InlineData("unknown", 404)]
    [InlineData("profile-only", 403)]
    [InlineData("anonymous", 401)]
    public async Task DeniedAsync(string variant, int status)
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        var (victimEmail, _) = await api.RegisterAsync();
        using var victimBrowser = api.Browser();
        var victim = await ManagerTokensAsync(victimBrowser, victimEmail);
        using var browser = api.Browser();
        var tokens = variant == "profile-only" ? await TokensAsync(browser, email) : await ManagerTokensAsync(browser, email);
        using var client = variant == "anonymous" ? api.Registration.Host.CreateClient() : Device(api, tokens);
        var target = variant == "unknown" ? Guid.NewGuid() : Session(victim);

        using var response = await SignOutAsync(client, target.ToString("D"));

        // Another account's device is answered exactly like a missing one, and keeps working.
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var victimClient = Device(api, victim);
        using var unaffected = await ProfileAsync(victimClient);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
    }
}
