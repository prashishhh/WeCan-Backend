using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.SessionsApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SignOutOtherSessions: <c>DELETE /api/v1/sessions/others</c>, every device but the calling one.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SignOutOtherSessionsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        var (otherEmail, _) = await api.RegisterAsync();
        var devices = new List<System.Text.Json.Nodes.JsonObject>();
        for (var device = 0; device < 3; device++)
        {
            using var browser = api.Browser();
            devices.Add(await ManagerTokensAsync(browser, email));
        }

        using var strangerBrowser = api.Browser();
        var stranger = await ManagerTokensAsync(strangerBrowser, otherEmail);
        using var keeper = Device(api, devices[0]);

        using var response = await SignOutAsync(keeper, "others");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var kept = await ProfileAsync(keeper);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        foreach (var ended in devices.Skip(1))
        {
            using var client = Device(api, ended);
            await AssertUnauthenticatedAsync(await ProfileAsync(client));
        }

        // Another account is untouched, and repeating the request changes nothing more.
        using var strangerClient = Device(api, stranger);
        using var unaffected = await ProfileAsync(strangerClient);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
        using var again = await SignOutAsync(keeper, "others");
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(2, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'session.signed_out'",
            userId));
    }

    [Theory]
    [InlineData("anonymous", 401)]
    [InlineData("profile-only", 403)]
    public async Task DeniedAsync(string variant, int status)
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var otherBrowser = api.Browser();
        var other = await ManagerTokensAsync(otherBrowser, email);
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);
        using var client = variant == "anonymous" ? api.Registration.Host.CreateClient() : Device(api, tokens);

        using var response = await SignOutAsync(client, "others");

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var otherClient = Device(api, other);
        using var unaffected = await ProfileAsync(otherClient);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
    }
}
