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
/// Stands in for Apple's servers: discovery, signing keys, the token endpoint and the revocation endpoint, answered
/// from memory. Every request
/// the server sends to Apple reaches this handler instead of the network.
/// </summary>
/// <remarks>
/// Apple has no client secret: the server signs a short-lived ES256 client assertion with its Sign in with Apple key
/// for every code exchange. The token endpoint checks that assertion against the public half of the key the fake
/// generated, then the code, and returns an identity token signed with a key only this fake holds. Apple sends
/// <c>email_verified</c> as the string <c>"true"</c>, so the fake does too.
/// </remarks>
internal sealed class FakeApple : IDisposable
{
    public const string Issuer = "https://appleid.apple.com";
    public const string ClientId = "com.wecan.signin.test";
    public const string TeamId = "TEAM123456";
    public const string KeyId = "KEY1234567";
    public const string AuthorizationEndpoint = Issuer + "/auth/authorize";
    private const string TokenEndpoint = Issuer + "/auth/token";
    private const string KeysEndpoint = Issuer + "/auth/keys";
    private const string RevocationEndpoint = Issuer + "/auth/revoke";

    private readonly RSA key = RSA.Create(2048);
    private readonly ECDsa clientKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ConcurrentDictionary<string, Approval> approvals = new(StringComparer.Ordinal);
    private readonly Func<DateTimeOffset> clock;
    private int tokenRequests;

    public FakeApple(Func<DateTimeOffset> clock)
    {
        this.clock = clock;
        KeyPath = Path.Combine(Path.GetTempPath(), $"wecan-apple-{Guid.NewGuid():N}.p8");
        File.WriteAllText(KeyPath, clientKey.ExportPkcs8PrivateKeyPem());
    }

    /// <summary>The PEM file holding the private key the server signs its client assertions with.</summary>
    public string KeyPath { get; }

    /// <summary>The settings that turn Apple sign-in on, pointing at this fake's key.</summary>
    public (string Key, string Value)[] Settings =>
    [
        ("Apple:ClientId", ClientId),
        ("Apple:TeamId", TeamId),
        ("Apple:KeyId", KeyId),
        ("Apple:KeyPath", KeyPath)
    ];

    /// <summary>How many times the server called the token endpoint.</summary>
    public int TokenRequests => Volatile.Read(ref tokenRequests);

    /// <summary>The last client assertion the server sent, once its signature and claims were checked.</summary>
    public JsonWebToken? LastAssertion { get; private set; }

    /// <summary>Every address the server called, in order.</summary>
    public ConcurrentQueue<string> Calls { get; } = new();

    /// <summary>The last refresh token issued for each Apple subject.</summary>
    public ConcurrentDictionary<string, string> RefreshTokens { get; } = new(StringComparer.Ordinal);

    /// <summary>The tokens the server revoked, with the type hint it sent.</summary>
    public ConcurrentQueue<(string Token, string? Hint)> Revoked { get; } = new();

    /// <summary>When set, the revocation endpoint answers with a server error, as during an outage at Apple.</summary>
    public bool RevocationFails { get; set; }

    /// <summary>A person at Apple, as the identity token describes them. Apple may share no address at all.</summary>
    public sealed record Person(string Subject, string? Email, bool PrivateRelay = false);

    private sealed record Approval(Person Person, string? Nonce, string? Challenge, string RedirectUri);

    /// <summary>A new handler that answers from this fake; the HTTP client factory may dispose it freely.</summary>
    public HttpMessageHandler CreateHandler() => new Handler(this);

    private sealed class Handler(FakeApple apple) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => apple.AnswerAsync(request, cancellationToken);
    }

    /// <summary>
    /// Approves the authorization request the server sent the browser to and returns the code Apple would post back.
    /// The request must ask for the code flow with a form post and the email scope, from WeCan's services identifier.
    /// </summary>
    public string Approve(Uri authorizationRequest, Person person)
    {
        Assert.StartsWith(AuthorizationEndpoint + "?", authorizationRequest.AbsoluteUri, StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(authorizationRequest.Query);
        Assert.Equal(ClientId, query["client_id"].ToString());
        Assert.Equal("code", query["response_type"].ToString());
        Assert.Equal("form_post", query["response_mode"].ToString());
        Assert.Contains("email", query["scope"].ToString().Split(' '));
        var code = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(24));
        approvals[code] = new Approval(person, query.TryGetValue("nonce", out var nonce) ? nonce.ToString() : null,
            query.TryGetValue("code_challenge", out var challenge) ? challenge.ToString() : null,
            query["redirect_uri"].ToString());
        return code;
    }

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
                ["revocation_endpoint"] = RevocationEndpoint,
                ["jwks_uri"] = KeysEndpoint,
                ["response_types_supported"] = new JsonArray("code"),
                ["response_modes_supported"] = new JsonArray("query", "fragment", "form_post"),
                ["subject_types_supported"] = new JsonArray("pairwise"),
                ["id_token_signing_alg_values_supported"] = new JsonArray("RS256"),
                ["scopes_supported"] = new JsonArray("openid", "email", "name"),
                ["token_endpoint_auth_methods_supported"] = new JsonArray("client_secret_post")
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
                    ["kid"] = "apple-test-key",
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

        if (request.Method == HttpMethod.Post && address == RevocationEndpoint)
        {
            return await RevokeAsync(request, cancellationToken);
        }

        throw new InvalidOperationException($"The test reached an unexpected address: {address}");
    }

    private async Task<HttpResponseMessage> TokenAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
        if (form["client_id"] != ClientId || !await AssertionIsValidAsync(form["client_secret"].ToString()))
        {
            return Error(HttpStatusCode.BadRequest, "invalid_client");
        }

        // Codes work once, as at Apple.
        if (form["grant_type"] != "authorization_code"
            || !approvals.TryRemove(form["code"].ToString(), out var approval)
            || form["redirect_uri"] != approval.RedirectUri
            || (approval.Challenge is not null && Base64UrlEncoder.Encode(SHA256.HashData(
                Encoding.ASCII.GetBytes(form["code_verifier"].ToString()))) != approval.Challenge))
        {
            return Error(HttpStatusCode.BadRequest, "invalid_grant");
        }

        var now = clock();
        var claims = new JsonObject
        {
            ["iss"] = Issuer,
            ["aud"] = ClientId,
            ["sub"] = approval.Person.Subject,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(10).ToUnixTimeSeconds(),
            ["auth_time"] = now.ToUnixTimeSeconds(),
            ["nonce_supported"] = true
        };
        if (approval.Person.Email is { } email)
        {
            claims["email"] = email;
            claims["email_verified"] = "true";
            claims["is_private_email"] = approval.Person.PrivateRelay ? "true" : "false";
        }

        if (approval.Nonce is { } nonce)
        {
            claims["nonce"] = nonce;
        }

        var refreshToken = "apple-refresh-" + Guid.NewGuid().ToString("N");
        RefreshTokens[approval.Person.Subject] = refreshToken;
        return Json(new JsonObject
        {
            ["access_token"] = "apple-access-" + Guid.NewGuid().ToString("N"),
            ["token_type"] = "Bearer",
            ["expires_in"] = 3600,
            ["refresh_token"] = refreshToken,
            ["id_token"] = Sign(claims)
        });
    }

    /// <summary>
    /// A server-to-server notification as Apple signs it: the event under <c>events</c>, as a JSON string by default
    /// or as an object, addressed to WeCan's services identifier unless another audience is given.
    /// </summary>
    public string Notification(string type, string subject, string? audience = null, DateTimeOffset? issuedAt = null,
        bool eventsAsString = true, RSA? signer = null)
    {
        var at = issuedAt ?? clock();
        var events = new JsonObject
        {
            ["type"] = type,
            ["sub"] = subject,
            ["event_time"] = at.ToUnixTimeMilliseconds()
        };
        var claims = new JsonObject
        {
            ["iss"] = Issuer,
            ["aud"] = audience ?? ClientId,
            ["iat"] = at.ToUnixTimeSeconds(),
            ["jti"] = Guid.NewGuid().ToString("N"),
            ["events"] = eventsAsString ? events.ToJsonString() : events
        };
        var credentials = new SigningCredentials(new RsaSecurityKey(signer ?? key) { KeyId = "apple-test-key" },
            SecurityAlgorithms.RsaSha256);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(
            claims.ToJsonString(), credentials);
    }

    // Revokes as Apple does: the same client assertion as the token endpoint, then the token, answered with 200 and
    // no body.
    private async Task<HttpResponseMessage> RevokeAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
        if (form["client_id"] != ClientId || !await AssertionIsValidAsync(form["client_secret"].ToString()))
        {
            return Error(HttpStatusCode.BadRequest, "invalid_client");
        }

        if (RevocationFails)
        {
            return Error(HttpStatusCode.ServiceUnavailable, "temporarily_unavailable");
        }

        if (string.IsNullOrEmpty(form["token"]))
        {
            return Error(HttpStatusCode.BadRequest, "invalid_request");
        }

        Revoked.Enqueue((form["token"].ToString(),
            form.TryGetValue("token_type_hint", out var hint) ? hint.ToString() : null));
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    // Checks the client assertion as Apple does: ES256 with the registered key identifier, issued by the team for the
    // services identifier, addressed to Apple, and short-lived.
    private async Task<bool> AssertionIsValidAsync(string assertion)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(assertion, new TokenValidationParameters
        {
            IssuerSigningKey = new ECDsaSecurityKey(clientKey) { KeyId = KeyId },
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidIssuer = TeamId,
            ValidAudiences = [Issuer, Issuer + "/"],
            RequireExpirationTime = true,
            LifetimeValidator = (notBefore, expires, _, _) => expires is { } end && end > clock().UtcDateTime
                && end <= clock().UtcDateTime.AddMonths(6)
        });
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token
            || token.Kid != KeyId || token.Subject != ClientId)
        {
            return false;
        }

        LastAssertion = token;
        return true;
    }

    private string Sign(JsonObject claims)
    {
        var credentials = new SigningCredentials(new RsaSecurityKey(key) { KeyId = "apple-test-key" },
            SecurityAlgorithms.RsaSha256);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(
            claims.ToJsonString(), credentials);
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

    public void Dispose()
    {
        key.Dispose();
        clientKey.Dispose();
        File.Delete(KeyPath);
    }
}
