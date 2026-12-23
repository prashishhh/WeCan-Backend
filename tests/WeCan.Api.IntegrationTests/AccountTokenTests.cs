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
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Login step 2D: <c>GET /api/v1/users/me</c> with access tokens from WeCan's own token server, checked against the
/// device session on every request, while tokens from the external provider keep working (decision 0003).
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AccountTokenTests
{
    private const string Route = "/api/v1/users/me";
    private const string ExternalIssuer = "https://identity.example.invalid";

    [Fact]
    public async Task SignedInAccountReadsItsOwnProfileAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        var (_, otherId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);

        // A forged account id in the request changes nothing: only the token's subject counts.
        using var client = Bearer(api, tokens);
        client.DefaultRequestHeaders.Add("X-User-Id", otherId.ToString("D"));
        using var response = await client.GetAsync(new Uri($"{Route}?userId={otherId:D}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var profile = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.Equal(2, profile.Count);
        Assert.Equal(userId.ToString("D"), profile["id"]!.GetValue<string>());
        Assert.Equal(await api.Registration.ScalarAsync<string>(
            "SELECT display_name FROM wecan.user_profiles WHERE user_id = $1", userId),
            profile["displayName"]!.GetValue<string>());
    }

    [Fact]
    public async Task AccessTokenExpiresAfterFifteenMinutesAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = Bearer(api, await TokensAsync(browser, email));

        api.Registration.Clock.Advance(TimeSpan.FromMinutes(14));
        using var fresh = await client.GetAsync(new Uri(Route, UriKind.Relative));
        api.Registration.Clock.Advance(TimeSpan.FromMinutes(2));
        using var expired = await client.GetAsync(new Uri(Route, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
        await AssertUnauthenticatedAsync(expired);
    }

    [Fact]
    public async Task SignedOutDeviceStopsOnItsNextRequestAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        var devices = new List<JsonObject>();
        for (var device = 0; device < DeviceSessions.MaxActive; device++)
        {
            using var browser = api.Browser();
            devices.Add(await TokensAsync(browser, email));
        }

        using var first = Bearer(api, devices[0]);
        using var before = await first.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        // A sixth device signs the first one out; the first one's unexpired access token stops working at once.
        using var sixth = api.Browser();
        using var full = await SignInAsync(sixth, email);
        var html = await full.Content.ReadAsStringAsync();
        using var chosen = await PostAsync(sixth, [.. HiddenFields(html), new("action", "replace"),
            new("session", Session(devices[0]).ToString("D"))]);
        Assert.Equal(HttpStatusCode.Redirect, chosen.StatusCode);

        using var after = await first.GetAsync(new Uri(Route, UriKind.Relative));
        await AssertUnauthenticatedAsync(after);
        using var second = Bearer(api, devices[1]);
        using var others = await second.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, others.StatusCode);
    }

    [Fact]
    public async Task RefreshTokenReuseEndsTheAccessTokenTooAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);
        var original = tokens["refresh_token"]!.GetValue<string>();
        using var rotated = await RefreshAsync(browser, original);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var current = JsonNode.Parse(await rotated.Content.ReadAsStringAsync())!.AsObject();

        // Replaying the old refresh token after the grace period revokes the whole sign-in.
        api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        using var replayed = await RefreshAsync(browser, original);
        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);

        using var client = Bearer(api, current);
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));
        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task SuspendedAccountIsForbiddenLikeExternalTokensAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = Bearer(api, await TokensAsync(browser, email));

        await OwnerExecuteAsync($"UPDATE wecan.users SET status = 2 WHERE id = '{userId:D}'");
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));

        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.Forbidden, "forbidden");
        Assert.DoesNotContain("displayName", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IdleSessionRefusesEvenAnUnexpiredTokenAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var session = Session(await TokensAsync(browser, email));

        // A token signed with the server's own key, still within its lifetime, for a session unused for 30 days.
        api.Registration.Clock.Advance(DeviceSessions.IdleLifetime + TimeSpan.FromMinutes(1));
        using var client = Forged(api, userId, session);
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));

        await AssertUnauthenticatedAsync(response);
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("tampered")]
    [InlineData("other-key")]
    [InlineData("wrong-audience")]
    [InlineData("wrong-type")]
    [InlineData("no-session")]
    [InlineData("other-account")]
    [InlineData("external-key")]
    [InlineData("opaque")]
    public async Task OnlyGenuineLiveTokensAreAcceptedAsync(string variant)
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        var (_, otherId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);
        var session = Session(tokens);
        var genuine = tokens["access_token"]!.GetValue<string>();
        using var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", variant switch
        {
            "valid" => Mint(api, userId, session),
            "tampered" => genuine[..^4] + (genuine[^4..] == "AAAA" ? "BBBB" : "AAAA"),
            "other-key" => Mint(api, userId, session, key: NewRsaKey()),
            "wrong-audience" => Mint(api, userId, session, audience: "another-api"),
            "wrong-type" => Mint(api, userId, session, type: "JWT"),
            "no-session" => Mint(api, userId, session: null),
            // The session belongs to the first account, so naming another account in the same token fails.
            "other-account" => Mint(api, otherId, session),
            "external-key" => Mint(api, userId, session,
                key: new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32))),
            _ => "opaque-registration-like-value"
        });

        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));

        if (variant == "valid")
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return;
        }

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task ExternalProviderTokensStillWorkWithTheTokenServerOnAsync()
    {
        await using var api = new SignInApi();
        var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        var metadata = new OpenIdConnectConfiguration { Issuer = ExternalIssuer };
        metadata.SigningKeys.Add(key);
        await using var host = api.Registration.Host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
                options => options.Configuration = metadata)));

        async Task<HttpResponseMessage> ReadAsync(string issuer, string subject)
        {
            using var client = host.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Write(new()
            {
                Issuer = issuer,
                Audience = "wecan-tests",
                TokenType = "at+jwt",
                Subject = new ClaimsIdentity([new("sub", subject), new("scope", "profile:read")]),
                IssuedAt = DateTime.UtcNow,
                NotBefore = DateTime.UtcNow,
                Expires = DateTime.UtcNow.AddMinutes(5),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
            }));
            return await client.GetAsync(new Uri(Route, UriKind.Relative));
        }

        using var external = await ReadAsync(ExternalIssuer, "alice");
        Assert.Equal(HttpStatusCode.OK, external.StatusCode);
        Assert.Equal("Alice", JsonNode.Parse(await external.Content.ReadAsStringAsync())!["displayName"]!
            .GetValue<string>());

        // The external provider's key cannot speak for WeCan: a token claiming the WeCan issuer is refused.
        var (_, userId) = await api.RegisterAsync();
        using var impostor = await ReadAsync(TokenServerHost.Issuer, userId.ToString("D"));
        await AssertUnauthenticatedAsync(impostor);
    }

    private static async Task AssertUnauthenticatedAsync(HttpResponseMessage response)
    {
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.Contains(response.Headers.WwwAuthenticate, entry => entry.Scheme == "Bearer");
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("displayName", body, StringComparison.Ordinal);
        Assert.DoesNotContain("session", body, StringComparison.OrdinalIgnoreCase);
    }

    private static HttpClient Bearer(SignInApi api, JsonObject tokens)
    {
        var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens["access_token"]!.GetValue<string>());
        return client;
    }

    private static HttpClient Forged(SignInApi api, Guid userId, Guid session)
    {
        var client = api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Mint(api, userId, session));
        return client;
    }

    private static Guid Session(JsonObject tokens) =>
        Guid.Parse(Segment(tokens["access_token"]!.GetValue<string>(), 1)["sid"]!.GetValue<string>());

    private static RsaSecurityKey NewRsaKey() => new(RSA.Create(3072));

    // A token shaped like the server's own, valid on the test clock, with one property changed.
    private static string Mint(SignInApi api, Guid userId, Guid? session, SecurityKey? key = null,
        string audience = "wecan-tests", string type = "at+jwt")
    {
        if (key is null)
        {
            var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(TokenServerHost.TestKeys.SigningPath));
            key = new RsaSecurityKey(rsa);
        }

        var claims = new List<Claim> { new("sub", userId.ToString("D")), new("scope", "profile:read") };
        if (session is { } sid)
        {
            claims.Add(new Claim("sid", sid.ToString("D")));
        }

        var now = api.Registration.Clock.GetUtcNow().UtcDateTime;
        return Write(new SecurityTokenDescriptor
        {
            Issuer = TokenServerHost.Issuer,
            Audience = audience,
            TokenType = type,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(10),
            SigningCredentials = new SigningCredentials(key, key is SymmetricSecurityKey
                ? SecurityAlgorithms.HmacSha256 : SecurityAlgorithms.RsaSha256)
        });
    }

    private static string Write(SecurityTokenDescriptor descriptor) =>
        new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
}
