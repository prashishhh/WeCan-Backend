using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using Npgsql;
using WeCan.Api.Common;
using WeCan.Infrastructure.Identity.Tokens;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// The OpenIddict authorization server of step 2A, through the real pipeline on the disposable database: off by
/// default, refused without safe settings, and when on, only authorization code with PKCE S256 and refresh tokens for
/// the registered app client.
/// </summary>
[Collection(Name)]
public sealed class TokenServerTests
{
    /// <summary>Serializes the tests that rewrite the shared client registration.</summary>
    public const string Name = "Token server";

    private const string Issuer = TokenServerHost.Issuer;
    private const string Redirect = TokenServerHost.Redirect;

    [Fact]
    public async Task ServerIsOffUnlessEnabledAsync()
    {
        await using var host = ApiPolicyTests.CreateHost();
        using var client = host.CreateClient();

        using var discovery = await client.GetAsync(new Uri("/.well-known/openid-configuration", UriKind.Relative));
        using var token = await client.PostAsync(new Uri("/connect/token", UriKind.Relative),
            new FormUrlEncodedContent([new("grant_type", "refresh_token")]));
        using var authorize = await client.GetAsync(TokenServerHost.AuthorizeUri());

        // Nothing answers these paths: the fallback policy challenges the anonymous caller like any unknown route.
        Assert.Equal(HttpStatusCode.Unauthorized, discovery.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, token.StatusCode);
        Assert.NotEqual("application/json", discovery.Content.Headers.ContentType?.MediaType);
        // The sign-in page's route exists, but without a token server there is no request for it to serve.
        Assert.Equal(HttpStatusCode.NotFound, authorize.StatusCode);
        Assert.DoesNotContain("<form", await authorize.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiscoveryOffersOnlyCodeWithPkceAndRefreshAsync()
    {
        await using var host = EnabledHost();
        using var client = Client(host);

        var discovery = await GetJsonAsync(client, "/.well-known/openid-configuration");

        Assert.Equal(Issuer, discovery["issuer"]!.GetValue<string>());
        Assert.Equal($"{Issuer}connect/authorize", discovery["authorization_endpoint"]!.GetValue<string>());
        Assert.Equal($"{Issuer}connect/token", discovery["token_endpoint"]!.GetValue<string>());
        Assert.Equal(["authorization_code", "refresh_token"], Strings(discovery["grant_types_supported"]));
        Assert.Equal(["code"], Strings(discovery["response_types_supported"]));
        Assert.Equal(["S256"], Strings(discovery["code_challenge_methods_supported"]));
        Assert.Contains("profile:read", Strings(discovery["scopes_supported"]));
    }

    [Fact]
    public async Task KeySetPublishesOnlyThePublicSigningKeyAsync()
    {
        await using var host = EnabledHost();
        using var client = Client(host);
        var discovery = await GetJsonAsync(client, "/.well-known/openid-configuration");

        var keys = await GetJsonAsync(client, new Uri(discovery["jwks_uri"]!.GetValue<string>()).AbsolutePath);

        var key = Assert.Single(keys["keys"]!.AsArray())!.AsObject();
        Assert.Equal("RSA", key["kty"]!.GetValue<string>());
        Assert.Equal("sig", key["use"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(key["kid"]!.GetValue<string>()));
        foreach (var secret in new[] { "d", "p", "q", "dp", "dq", "qi" })
        {
            Assert.False(key.ContainsKey(secret), $"The key set exposes the private parameter {secret}.");
        }

        using var signing = RSA.Create();
        signing.ImportFromPem(await File.ReadAllTextAsync(TokenServerHost.TestKeys.SigningPath));
        Assert.Equal(Base64Url(signing.ExportParameters(false).Modulus!), key["n"]!.GetValue<string>());
    }

    [Fact]
    public async Task AppClientIsRegisteredAsPublicWithPkceAndOnlyItsRedirectsAsync()
    {
        await using (var first = EnabledHost(("TokenServer:RedirectUris", $"{Redirect}, com.wecan.app:/old")))
        {
            _ = first.CreateClient();
        }

        // A second start with fewer addresses replaces the list: a removed address stops working.
        await using var host = EnabledHost();
        _ = host.CreateClient();

        var client = await ClientRowAsync();
        Assert.Equal("public", client.Type);
        Assert.Null(client.Secret);
        Assert.Equal([Redirect], Strings(JsonNode.Parse(client.RedirectUris)));
        Assert.Equal(["ept:authorization", "ept:token", "gt:authorization_code", "gt:refresh_token", "rst:code",
            "scp:account:deactivate", "scp:account:delete", "scp:band:use", "scp:chat:use", "scp:discovery:use", "scp:profile:edit",
            "scp:profile:read", "scp:sessions:manage", "scp:sign-in-methods:manage"],
            Strings(JsonNode.Parse(client.Permissions)).Order(StringComparer.Ordinal));
        Assert.Equal(["ft:pkce"], Strings(JsonNode.Parse(client.Requirements)));
    }

    [Fact]
    public async Task ServersStartingTogetherRegisterOneClientAsync()
    {
        var hosts = Enumerable.Range(0, 4).Select(_ => EnabledHost()).ToArray();
        try
        {
            await Task.WhenAll(hosts.Select(host => Task.Run(() => host.CreateClient())));
        }
        finally
        {
            foreach (var host in hosts)
            {
                await host.DisposeAsync();
            }
        }

        await using var owner = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!);
        await using var count = owner.CreateCommand(
            "SELECT count(*) FROM wecan.openiddict_applications WHERE client_id = 'wecan-app'");
        Assert.Equal(1L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task ValidAuthorizationRequestOpensTheSignInPageAsync()
    {
        await using var host = EnabledHost();
        using var client = Client(host);

        using var response = await AuthorizeAsync(client);

        // Accepted by every check, then shown the sign-in form. Nothing goes back to the app until the password.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Headers.Location);
    }

    [Theory]
    [InlineData("code_challenge", null, "invalid_request")]
    [InlineData("code_challenge_method", null, "invalid_request")]
    [InlineData("code_challenge_method", "plain", "invalid_request")]
    [InlineData("code_challenge_method", "s256", "invalid_request")]
    [InlineData("response_type", "token", "unsupported_response_type")]
    [InlineData("response_type", "code id_token", "unsupported_response_type")]
    [InlineData("scope", "profile:read admin", "invalid_scope")]
    public async Task UnsafeAuthorizationRequestsAreRefusedAsync(string parameter, string? value, string error)
    {
        await using var host = EnabledHost();
        using var client = Client(host);

        using var response = await AuthorizeAsync(client, (parameter, value));

        // OpenIddict answers some errors on its own page and sends others back to the registered app address.
        // Either way the request is refused with the expected error and never yields a code.
        if (response.StatusCode == HttpStatusCode.Redirect)
        {
            Assert.Contains($"error={error}", response.Headers.Location!.Query, StringComparison.Ordinal);
            Assert.DoesNotContain("code=", response.Headers.Location!.Query, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Null(response.Headers.Location);
            Assert.Contains(error, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("client_id", "someone-else")]
    [InlineData("redirect_uri", "com.wecan.app:/elsewhere")]
    [InlineData("redirect_uri", "https://attacker.example/callback")]
    public async Task UnknownClientOrAddressIsNeverRedirectedToAsync(string parameter, string value)
    {
        await using var host = EnabledHost();
        using var client = Client(host);

        using var response = await AuthorizeAsync(client, (parameter, value));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Theory]
    [InlineData("password", "invalid_request|unsupported_grant_type")]
    [InlineData("client_credentials", "invalid_request|unsupported_grant_type|unauthorized_client")]
    [InlineData("authorization_code", "invalid_grant")]
    [InlineData("refresh_token", "invalid_grant")]
    public async Task TokenEndpointRefusesOtherGrantsAndForgedValuesAsync(string grant, string errors)
    {
        await using var host = EnabledHost();
        using var client = Client(host);
        var logs = new GlobalExceptionHandlerTests.CapturedLogs();
        await using var logged = host.WithWebHostBuilder(builder => builder.ConfigureLogging(logging =>
            logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs)));
        using var loggedClient = Client(logged);
        const string Forged = "forged-secret-value-0123456789";

        using var response = await loggedClient.PostAsync(new Uri("/connect/token", UriKind.Relative),
            new FormUrlEncodedContent([
                new("grant_type", grant), new("client_id", TokenServerSettings.AppClientId),
                new("redirect_uri", Redirect), new("code", Forged), new("code_verifier", Forged),
                new("refresh_token", Forged), new("username", "person"), new("password", Forged)
            ]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Contains(body["error"]!.GetValue<string>(), errors.Split('|'));
        Assert.Null(body["access_token"]);
        // OpenIddict logs each request it extracts at Information, with the PKCE verifier in clear. The API holds its
        // categories at Warning, so no entry carries any submitted value.
        Assert.DoesNotContain(logs.Entries, e => e.Text.Contains(Forged, StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, e => e.Level < LogLevel.Warning
            && e.Category.StartsWith("OpenIddict", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TokenEndpointsAreRateLimitedPerAddressAsync()
    {
        await using var host = EnabledHost();
        using var client = Client(host);

        HttpStatusCode last = HttpStatusCode.OK;
        for (var request = 0; request <= RateLimits.TokenServerPerAddressPerHour && last != HttpStatusCode.TooManyRequests;
             request++)
        {
            using var response = await client.GetAsync(new Uri("/.well-known/openid-configuration", UriKind.Relative));
            last = response.StatusCode;
            if (last == HttpStatusCode.TooManyRequests)
            {
                Assert.Equal(RateLimits.TokenServerPerAddressPerHour, request);
                Assert.True(response.Headers.Contains("Retry-After"));
            }
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Fact]
    public void TokenScopesMatchTheApiPolicies()
    {
        Assert.Equal(Policies.ReadOwnProfile, TokenServerSettings.ProfileReadScope);
        Assert.Equal(Policies.ManageOwnSessions, TokenServerSettings.ManageSessionsScope);
        Assert.Equal(Policies.ManageOwnSignInMethods, TokenServerSettings.ManageSignInMethodsScope);
        Assert.Equal(Policies.DeleteOwnAccount, TokenServerSettings.DeleteAccountScope);
        Assert.Equal(Policies.DeactivateOwnAccount, TokenServerSettings.DeactivateAccountScope);
        Assert.Equal(Policies.EditOwnProfile, TokenServerSettings.EditProfileScope);
        Assert.Equal(Policies.UseDiscovery, TokenServerSettings.UseDiscoveryScope);
        Assert.Equal(Policies.UseChat, TokenServerSettings.UseChatScope);
    }

    [Theory]
    [InlineData("TokenServer:Issuer", "")]
    [InlineData("TokenServer:Issuer", "http://auth.wecan.test/")]
    [InlineData("TokenServer:Issuer", "https://auth.wecan.test/tenant")]
    [InlineData("TokenServer:RedirectUris", "")]
    [InlineData("TokenServer:RedirectUris", "http://app.example/callback")]
    [InlineData("TokenServer:RedirectUris", "com.wecan.app:/callback#fragment")]
    [InlineData("TokenServer:RedirectUris", "/relative")]
    [InlineData("TokenServer:SigningKeyPath", "/nonexistent/key.pem")]
    [InlineData("TokenServer:SigningKeyPath", "weak")]
    [InlineData("TokenServer:SigningKeyPath", "public")]
    [InlineData("TokenServer:EncryptionKeyPath", "same")]
    [InlineData("ConnectionStrings:WeCanTokens", "")]
    [InlineData("ConnectionStrings:WeCanTokenClients", "")]
    [InlineData("ConnectionStrings:WeCanSignIn", "")]
    [InlineData("ConnectionStrings:WeCanSessions", "")]
    [InlineData("Authentication:Audience", "")]
    public async Task UnsafeSettingsStopStartupAsync(string key, string value)
    {
        var keys = TokenServerHost.TestKeys;
        value = value switch
        {
            "weak" => keys.WeakPath,
            "public" => keys.PublicPath,
            "same" => keys.SigningPath,
            _ => value
        };
        await using var host = EnabledHost((key, value));

        Assert.ThrowsAny<InvalidOperationException>(() => host.CreateClient());
    }

    private static WebApplicationFactory<Program> EnabledHost(params (string Key, string Value)[] overrides) =>
        TokenServerHost.Create(null, overrides);

    private static HttpClient Client(WebApplicationFactory<Program> host) => TokenServerHost.Client(host);

    private static Task<HttpResponseMessage> AuthorizeAsync(HttpClient client,
        params (string Name, string? Value)[] changes) => client.GetAsync(TokenServerHost.AuthorizeUri(changes));

    private static async Task<JsonObject> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
    }

    private static string[] Strings(JsonNode? node) => node!.AsArray().Select(n => n!.GetValue<string>()).ToArray();

    private static string Base64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task<(string Type, string? Secret, string RedirectUris, string Permissions, string Requirements)>
        ClientRowAsync()
    {
        await using var owner = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!);
        await using var command = owner.CreateCommand("""
            SELECT client_type, client_secret, redirect_uris, permissions, requirements
            FROM wecan.openiddict_applications WHERE client_id = 'wecan-app'
            """);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetString(0), await reader.IsDBNullAsync(1) ? null : reader.GetString(1), reader.GetString(2),
            reader.GetString(3), reader.GetString(4));
    }
}
