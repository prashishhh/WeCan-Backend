using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.SessionsApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SignOutCurrentSession: <c>DELETE /api/v1/sessions/current</c>, the app's log-out.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SignOutCurrentSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var phoneBrowser = api.Browser();
        var phone = await ManagerTokensAsync(phoneBrowser, email);
        using var laptopBrowser = api.Browser();
        var laptop = await ManagerTokensAsync(laptopBrowser, email);
        using var phoneClient = Device(api, phone);

        using var response = await SignOutAsync(phoneClient, "current");

        // Both of the phone's tokens stop working; the other device is untouched.
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await AssertUnauthenticatedAsync(await ProfileAsync(phoneClient));
        using var refresh = await RefreshAsync(phoneBrowser, phone["refresh_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
        using var laptopClient = Device(api, laptop);
        using var other = await ProfileAsync(laptopClient);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Theory]
    [InlineData("anonymous", 401)]
    [InlineData("profile-only", 403)]
    [InlineData("repeated", 401)]
    public async Task DeniedAsync(string variant, int status)
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = variant == "profile-only" ? await TokensAsync(browser, email) : await ManagerTokensAsync(browser, email);
        using var client = variant == "anonymous" ? api.Registration.Host.CreateClient() : Device(api, tokens);
        if (variant == "repeated")
        {
            using var first = await SignOutAsync(client, "current");
            Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        }

        using var response = await SignOutAsync(client, "current");

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        if (variant == "profile-only")
        {
            // A token that may not manage devices changes nothing.
            using var still = await ProfileAsync(client);
            Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        }
    }
}
