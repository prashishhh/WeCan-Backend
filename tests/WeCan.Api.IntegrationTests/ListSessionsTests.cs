using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.SessionsApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListSessions: <c>GET /api/v1/sessions</c>, the devices signed in to the caller's own account.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListSessionsTests
{
    private const string IPhone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15";
    private const string Android = "Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        var (otherEmail, _) = await api.RegisterAsync();
        using var phone = api.Browser();
        phone.DefaultRequestHeaders.UserAgent.ParseAdd(IPhone);
        var first = await ManagerTokensAsync(phone, email);
        var signedInAt = api.Registration.Clock.GetUtcNow();
        api.Registration.Clock.Advance(TimeSpan.FromHours(1));
        using var tablet = api.Browser();
        tablet.DefaultRequestHeaders.UserAgent.ParseAdd(Android);
        var second = await ManagerTokensAsync(tablet, email);
        using var stranger = api.Browser();
        await ManagerTokensAsync(stranger, otherEmail);

        using var client = Device(api, second);
        using var response = await ListAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.Single(body);
        var sessions = body["sessions"]!.AsArray();
        // Only the caller's two devices, the most recently used first, and nothing beyond the approved fields.
        Assert.Equal(2, sessions.Count);
        var newest = sessions[0]!.AsObject();
        var oldest = sessions[1]!.AsObject();
        Assert.Equal(["current", "device", "id", "lastUsedAt", "signedInAt"],
            newest.Select(property => property.Key).Order(StringComparer.Ordinal));
        Assert.Equal(Session(second).ToString("D"), newest["id"]!.GetValue<string>());
        Assert.Equal("Android device", newest["device"]!.GetValue<string>());
        Assert.True(newest["current"]!.GetValue<bool>());
        Assert.Equal(Session(first).ToString("D"), oldest["id"]!.GetValue<string>());
        Assert.Equal("iPhone", oldest["device"]!.GetValue<string>());
        Assert.False(oldest["current"]!.GetValue<bool>());
        Assert.Equal(signedInAt, oldest["signedInAt"]!.GetValue<DateTimeOffset>());
    }

    [Fact]
    public async Task RoutesAreAbsentWithoutTheTokenServerAsync()
    {
        // An external provider's token that carries the scope reaches the route, which does not exist here.
        var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        var metadata = new OpenIdConnectConfiguration { Issuer = "https://identity.example.invalid" };
        metadata.SigningKeys.Add(key);
        await using var root = ApiPolicyTests.CreateHost();
        await using var host = root.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
                options => options.Configuration = metadata)));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = "https://identity.example.invalid",
                Audience = "wecan-tests",
                TokenType = "at+jwt",
                Subject = new ClaimsIdentity([new("sub", "alice"), new("scope", "sessions:manage")]),
                Expires = DateTime.UtcNow.AddMinutes(5),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
            }));

        using var list = await ListAsync(client);
        using var others = await SignOutAsync(client, "others");

        await RegistrationApi.AssertProblemAsync(list, HttpStatusCode.NotFound, "not_found");
        await RegistrationApi.AssertProblemAsync(others, HttpStatusCode.NotFound, "not_found");
    }

    [Theory]
    [InlineData("anonymous", 401)]
    [InlineData("profile-only", 403)]
    [InlineData("suspended", 403)]
    [InlineData("signed-out", 401)]
    public async Task DeniedAsync(string caller, int status)
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = caller == "profile-only" ? await TokensAsync(browser, email) : await ManagerTokensAsync(browser, email);
        using var client = caller == "anonymous" ? api.Registration.Host.CreateClient() : Device(api, tokens);
        if (caller == "suspended")
        {
            await OwnerExecuteAsync($"UPDATE wecan.users SET status = 2 WHERE id = '{userId:D}'");
        }
        else if (caller == "signed-out")
        {
            using var ended = await SignOutAsync(client, "current");
            Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        }

        using var response = await ListAsync(client);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("device", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
