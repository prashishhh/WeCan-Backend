using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Infrastructure.Identity.Tokens;

namespace WeCan.Api.IntegrationTests;

/// <summary>Hosts with the token server switched on, with synthetic keys and the app's test return address.</summary>
internal static class TokenServerHost
{
    public const string Issuer = "https://auth.wecan.test/";
    public const string Redirect = "com.wecan.app:/oauth/callback";

    // A PKCE S256 pair from RFC 7636 appendix B.
    public const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    public const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    /// <summary>The synthetic key of the codes that are kept after a ban, one for each run.</summary>
    public static readonly string BanKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static readonly Lazy<Keys> SharedKeys = new(Keys.Create);

    public static Keys TestKeys => SharedKeys.Value;

    /// <summary>The token server settings, applied on top of any host.</summary>
    public static Dictionary<string, string> Settings(params (string Key, string Value)[] overrides)
    {
        var keys = SharedKeys.Value;
        var settings = new Dictionary<string, string>
        {
            ["TokenServer:Enabled"] = "true",
            ["TokenServer:Issuer"] = Issuer,
            ["TokenServer:RedirectUris"] = Redirect,
            ["TokenServer:SigningKeyPath"] = keys.SigningPath,
            ["TokenServer:EncryptionKeyPath"] = keys.EncryptionPath,
            ["ConnectionStrings:WeCanTokens"] = Environment.GetEnvironmentVariable("WECAN_TEST_TOKENS")!,
            ["ConnectionStrings:WeCanTokenClients"] = Environment.GetEnvironmentVariable("WECAN_TEST_TOKEN_CLIENTS")!,
            ["ConnectionStrings:WeCanSessions"] = Environment.GetEnvironmentVariable("WECAN_TEST_SESSIONS")!,
            ["ConnectionStrings:WeCanSignIn"] = Environment.GetEnvironmentVariable("WECAN_TEST_SIGNIN")!,
            ["ConnectionStrings:WeCanPasswordReset"] = Environment.GetEnvironmentVariable("WECAN_TEST_PASSWORD_RESET")!,
            ["ConnectionStrings:WeCanExternalSignIn"] = Environment.GetEnvironmentVariable("WECAN_TEST_EXTERNAL_SIGNIN")!,
            ["ConnectionStrings:WeCanProviderLinks"] = Environment.GetEnvironmentVariable("WECAN_TEST_PROVIDER_LINKS")!,
            ["ConnectionStrings:WeCanAccountDeletion"] =
                Environment.GetEnvironmentVariable("WECAN_TEST_ACCOUNT_DELETION")!,
            ["ConnectionStrings:WeCanAccountNames"] = Environment.GetEnvironmentVariable("WECAN_TEST_ACCOUNT_NAMES")!,
            ["ConnectionStrings:WeCanDiscoveryProfile"] =
                Environment.GetEnvironmentVariable("WECAN_TEST_DISCOVERY_PROFILE")!,
            ["ConnectionStrings:WeCanSafety"] = Environment.GetEnvironmentVariable("WECAN_TEST_SAFETY")!,
            ["ConnectionStrings:WeCanDiscovery"] = Environment.GetEnvironmentVariable("WECAN_TEST_DISCOVERY")!,
            ["ConnectionStrings:WeCanChat"] = Environment.GetEnvironmentVariable("WECAN_TEST_CHAT")!,
            ["ConnectionStrings:WeCanConnections"] = Environment.GetEnvironmentVariable("WECAN_TEST_CONNECTIONS")!,
            ["ConnectionStrings:WeCanNotifications"] = Environment.GetEnvironmentVariable("WECAN_TEST_NOTIFICATIONS")!,
            ["ConnectionStrings:WeCanStaff"] = Environment.GetEnvironmentVariable("WECAN_TEST_STAFF")!,
            ["ConnectionStrings:WeCanModeration"] = Environment.GetEnvironmentVariable("WECAN_TEST_MODERATION")!,
            ["ConnectionStrings:WeCanPhotos"] = Environment.GetEnvironmentVariable("WECAN_TEST_PHOTOS")!,
            ["ConnectionStrings:WeCanPeople"] = Environment.GetEnvironmentVariable("WECAN_TEST_PEOPLE")!,
            ["ConnectionStrings:WeCanNow"] = Environment.GetEnvironmentVariable("WECAN_TEST_NOW")!,
            ["ConnectionStrings:WeCanActivities"] = Environment.GetEnvironmentVariable("WECAN_TEST_ACTIVITIES")!,
            ["ConnectionStrings:WeCanCommunities"] = Environment.GetEnvironmentVariable("WECAN_TEST_COMMUNITIES")!,
            ["ConnectionStrings:WeCanEvents"] = Environment.GetEnvironmentVariable("WECAN_TEST_EVENTS")!,
            ["ConnectionStrings:WeCanPlaces"] = Environment.GetEnvironmentVariable("WECAN_TEST_PLACES")!,
            ["ConnectionStrings:WeCanOpportunities"] = Environment.GetEnvironmentVariable("WECAN_TEST_OPPORTUNITIES")!,
            ["Band:Enabled"] = "true",
            ["ConnectionStrings:WeCanBand"] = Environment.GetEnvironmentVariable("WECAN_TEST_BAND")!,
            ["Staff:DashboardUrl"] = "https://staff.wecan.test",
            ["BanRecords:Enabled"] = "true",
            ["BanRecords:Key"] = BanKey
        };
        foreach (var (key, value) in overrides)
        {
            settings[key] = value;
        }

        return settings;
    }

    /// <summary>The production configuration with the token server on.</summary>
    public static WebApplicationFactory<Program> Create(IPAddress? clientAddress = null,
        params (string Key, string Value)[] overrides) =>
        ApiPolicyTests.CreateHost(clientAddress).WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in Settings(overrides))
            {
                builder.UseSetting(key, value);
            }
        });

    // Requests go to the issuer's host over HTTPS, as in production. OpenIddict refuses plain HTTP outside development.
    // Cookies are kept and redirects are not followed.
    public static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateDefaultClient(new Uri(Issuer),
            new BrowserCookies(host.Services.GetRequiredService<TimeProvider>()));

    /// <summary>The authorization request the app sends, with any parameter changed or removed (null).</summary>
    public static Uri AuthorizeUri(params (string Name, string? Value)[] changes)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = TokenServerSettings.AppClientId,
            ["redirect_uri"] = Redirect,
            ["response_type"] = "code",
            ["scope"] = "profile:read offline_access",
            ["state"] = "state-1",
            ["code_challenge"] = Challenge,
            ["code_challenge_method"] = "S256"
        };
        foreach (var (name, value) in changes)
        {
            parameters[name] = value;
        }

        var query = string.Join('&', parameters.Where(p => p.Value is not null)
            .Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value!)}"));
        return new Uri($"/connect/authorize?{query}", UriKind.Relative);
    }

    /// <summary>Synthetic test keys, written once per run to a private temporary folder.</summary>
    internal sealed record Keys(string SigningPath, string EncryptionPath, string WeakPath, string PublicPath)
    {
        public static Keys Create()
        {
            var folder = Directory.CreateTempSubdirectory("wecan-token-keys-").FullName;
            string Write(string name, string pem)
            {
                var path = Path.Combine(folder, name);
                File.WriteAllText(path, pem);
                return path;
            }

            using var signing = RSA.Create(3072);
            using var encryption = RSA.Create(3072);
            using var weak = RSA.Create(2048);
            return new Keys(Write("signing.pem", signing.ExportRSAPrivateKeyPem()),
                Write("encryption.pem", encryption.ExportRSAPrivateKeyPem()),
                Write("weak.pem", weak.ExportRSAPrivateKeyPem()),
                Write("public.pem", signing.ExportSubjectPublicKeyInfoPem()));
        }
    }
}
