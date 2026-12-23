using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Stands in for Google's servers: discovery, signing keys and the token endpoint, answered from memory. Every
/// request the server sends to Google reaches this handler instead of the network.
/// </summary>
/// <remarks>
/// A test plays the person at Google by approving the authorization request the server sent the browser to, which
/// yields the code that Google would put in the callback. The token endpoint checks the client credentials, the code
/// and its PKCE verifier like Google, and returns an identity token signed with a key only this fake holds.
/// </remarks>
internal sealed class FakeGoogle : IDisposable
{
    public const string Issuer = "https://accounts.google.com";
    public const string ClientId = "wecan-test.apps.googleusercontent.com";
    public const string ClientSecret = "test-google-secret";
    public const string AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string KeysEndpoint = "https://www.googleapis.com/oauth2/v3/certs";

    private readonly RSA key = RSA.Create(2048);
    private readonly ConcurrentDictionary<string, Approval> approvals = new(StringComparer.Ordinal);
    private readonly Func<DateTimeOffset> clock;

    public FakeGoogle(Func<DateTimeOffset> clock) => this.clock = clock;

    /// <summary>A new handler that answers from this fake; the HTTP client factory may dispose it freely.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    private sealed class Handler(FakeGoogle google) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => google.AnswerAsync(request, cancellationToken);
    }

    /// <summary>The settings that turn Google sign-in on, pointing at this fake.</summary>
    public static (string Key, string Value)[] Settings =>
    [
        ("Google:ClientId", ClientId),
        ("Google:ClientSecret", ClientSecret)
    ];

    private int tokenRequests;

    /// <summary>How many times the server called the token endpoint.</summary>
    public int TokenRequests => Volatile.Read(ref tokenRequests);

    /// <summary>Signs the identity token with a key Google never published, to test that it is refused.</summary>
    public bool SignWithUnknownKey { get; set; }

    /// <summary>A person at Google, as the identity token describes them.</summary>
    public sealed record Person(string Subject, string? Email, bool EmailVerified = true);

    private sealed record Approval(Person Person, string? Nonce, string Challenge, string RedirectUri);

    /// <summary>
    /// Approves the authorization request the server sent the browser to and returns the code Google would send
    /// back. The request must ask for the code flow with PKCE S256 and the email scope, from WeCan's client.
    /// </summary>
    public string Approve(Uri authorizationRequest, Person person, Func<JsonObject, JsonObject>? claims = null)
    {
        Assert.StartsWith(AuthorizationEndpoint + "?", authorizationRequest.AbsoluteUri, StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(authorizationRequest.Query);
        Assert.Equal(ClientId, query["client_id"].ToString());
        Assert.Equal("code", query["response_type"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.Contains("email", query["scope"].ToString().Split(' '));
        Assert.Contains("openid", query["scope"].ToString().Split(' '));
        Assert.Equal("select_account", query["prompt"].ToString());
        var code = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(24));
        approvals[code] = new Approval(person, query["nonce"].ToString() is { Length: > 0 } nonce ? nonce : null,
            query["code_challenge"].ToString(), query["redirect_uri"].ToString());
        Shapers[code] = claims;
        return code;
    }

    private ConcurrentDictionary<string, Func<JsonObject, JsonObject>?> Shapers { get; } = new(StringComparer.Ordinal);

    /// <summary>Every address the server called, in order.</summary>
    public ConcurrentQueue<string> Calls { get; } = new();

    private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Calls.Enqueue($"{request.Method} {request.RequestUri}");
        var address = request.RequestUri!.GetLeftPart(UriPartial.Path);
        if (request.Method == HttpMethod.Get && address == Issuer + "/.well-known/openid-configuration")
        {
            return Json(new JsonObject
            {
                ["issuer"] = Issuer,
                ["authorization_endpoint"] = AuthorizationEndpoint,
                ["token_endpoint"] = TokenEndpoint,
                ["jwks_uri"] = KeysEndpoint,
                ["response_types_supported"] = new JsonArray("code", "token", "id_token"),
                ["subject_types_supported"] = new JsonArray("public"),
                ["id_token_signing_alg_values_supported"] = new JsonArray("RS256"),
                ["scopes_supported"] = new JsonArray("openid", "email", "profile"),
                ["token_endpoint_auth_methods_supported"] = new JsonArray("client_secret_post", "client_secret_basic"),
                ["code_challenge_methods_supported"] = new JsonArray("plain", "S256"),
                ["grant_types_supported"] = new JsonArray("authorization_code", "refresh_token")
            });
        }

        if (request.Method == HttpMethod.Get && address == KeysEndpoint)
        {
            var parameters = key.ExportParameters(false);
            return Json(new JsonObject
            {
                ["keys"] = new JsonArray(new JsonObject
                {
                    ["kty"] = "RSA",
                    ["use"] = "sig",
                    ["alg"] = "RS256",
                    ["kid"] = "google-test-key",
                    ["n"] = Base64UrlEncoder.Encode(parameters.Modulus),
                    ["e"] = Base64UrlEncoder.Encode(parameters.Exponent)
                })
            });
        }

        if (request.Method == HttpMethod.Post && address == TokenEndpoint)
        {
            Interlocked.Increment(ref tokenRequests);
            return await TokenAsync(request, cancellationToken);
        }

        throw new InvalidOperationException($"The test reached an unexpected address: {address}");
    }

    private async Task<HttpResponseMessage> TokenAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
        var (clientId, secret) = Credentials(request, form);
        if (clientId != ClientId || secret != ClientSecret)
        {
            return Error(HttpStatusCode.Unauthorized, "invalid_client");
        }

        // Codes work once, as at Google.
        if (form["grant_type"] != "authorization_code"
            || !approvals.TryRemove(form["code"].ToString(), out var approval)
            || form["redirect_uri"] != approval.RedirectUri
            || Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString())))
                != approval.Challenge)
        {
            return Error(HttpStatusCode.BadRequest, "invalid_grant");
        }

        Shapers.TryRemove(form["code"].ToString(), out var shape);
        var now = clock();
        var claims = new JsonObject
        {
            ["iss"] = Issuer,
            ["aud"] = ClientId,
            ["azp"] = ClientId,
            ["sub"] = approval.Person.Subject,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddHours(1).ToUnixTimeSeconds()
        };
        if (approval.Person.Email is { } email)
        {
            claims["email"] = email;
            claims["email_verified"] = approval.Person.EmailVerified;
        }

        if (approval.Nonce is { } nonce)
        {
            claims["nonce"] = nonce;
        }

        claims = shape?.Invoke(claims) ?? claims;
        return Json(new JsonObject
        {
            ["access_token"] = "google-access-" + Guid.NewGuid().ToString("N"),
            ["token_type"] = "Bearer",
            ["expires_in"] = 3599,
            ["scope"] = "openid https://www.googleapis.com/auth/userinfo.email",
            ["id_token"] = Sign(claims)
        });
    }

    private string Sign(JsonObject claims)
    {
        var signer = SignWithUnknownKey ? RSA.Create(2048) : key;
        var credentials = new SigningCredentials(new RsaSecurityKey(signer) { KeyId = "google-test-key" },
            SecurityAlgorithms.RsaSha256);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(
            claims.ToJsonString(), credentials, new Dictionary<string, object> { ["typ"] = "JWT" });
    }

    private static (string? ClientId, string? Secret) Credentials(HttpRequestMessage request,
        Dictionary<string, Microsoft.Extensions.Primitives.StringValues> form)
    {
        if (request.Headers.Authorization is { Scheme: "Basic", Parameter: { } basic })
        {
            var pair = Encoding.UTF8.GetString(Convert.FromBase64String(basic)).Split(':', 2);
            return (Uri.UnescapeDataString(pair[0]), Uri.UnescapeDataString(pair[1]));
        }

        return (form.TryGetValue("client_id", out var id) ? id.ToString() : null,
            form.TryGetValue("client_secret", out var secret) ? secret.ToString() : null);
    }

    private static HttpResponseMessage Json(JsonObject body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Error(HttpStatusCode status, string error) => new(status)
    {
        Content = new StringContent(new JsonObject { ["error"] = error }.ToJsonString(), Encoding.UTF8,
            "application/json")
    };

    public void Dispose() => key.Dispose();
}
