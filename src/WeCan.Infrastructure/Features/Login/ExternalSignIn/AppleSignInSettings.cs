using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace WeCan.Infrastructure.Features.Login.ExternalSignIn;

/// <summary>
/// The Apple sign-in settings, read and checked at startup so that a partial or broken configuration stops the
/// server instead of failing at the first sign-in.
/// </summary>
/// <param name="ClientId">The services identifier registered for web sign-in.</param>
/// <param name="TeamId">The Apple developer team identifier.</param>
/// <param name="SigningKey">The Sign in with Apple private key, with its key identifier.</param>
/// <param name="NotificationAudiences">
/// The identifiers Apple may address its server-to-server notifications to: the services identifier and, when set
/// with <c>Apple:AppBundleId</c>, the bundle identifier of the app whose group the services identifier belongs to.
/// </param>
internal sealed record AppleSignInSettings(string ClientId, string TeamId, ECDsaSecurityKey SigningKey,
    IReadOnlyList<string> NotificationAudiences)
{
    private static readonly string[] Names = ["ClientId", "TeamId", "KeyId", "KeyPath"];

    /// <summary>Returns the settings, or null when none of them is set. Some but not all of them is an error.</summary>
    public static AppleSignInSettings? Read(IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        var set = Names.Count(name => !string.IsNullOrWhiteSpace(section[name]));
        if (set == 0)
        {
            return null;
        }

        if (set != Names.Length)
        {
            throw new InvalidOperationException(
                "Configure all of Apple:ClientId, Apple:TeamId, Apple:KeyId and Apple:KeyPath, or none.");
        }

        var path = section["KeyPath"]!;
        if (!File.Exists(path))
        {
            throw new InvalidOperationException("Apple:KeyPath does not name a readable key file.");
        }

        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(File.ReadAllText(path));
        }
        catch (ArgumentException)
        {
            key.Dispose();
            throw new InvalidOperationException("Apple:KeyPath does not hold a PEM private key.");
        }

        // Apple issues P-256 keys for ES256 client assertions; any other curve would be refused at the first sign-in.
        if (key.KeySize != 256)
        {
            key.Dispose();
            throw new InvalidOperationException("Apple:KeyPath must hold a P-256 private key.");
        }

        var clientId = section["ClientId"]!.Trim();
        var bundleId = section["AppBundleId"]?.Trim();
        if (!string.IsNullOrEmpty(bundleId) && !bundleId.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))
        {
            key.Dispose();
            throw new InvalidOperationException("Apple:AppBundleId must be a bundle identifier, such as com.wecan.app.");
        }

        return new AppleSignInSettings(clientId, section["TeamId"]!.Trim(),
            new ECDsaSecurityKey(key) { KeyId = section["KeyId"]!.Trim() },
            string.IsNullOrEmpty(bundleId) ? [clientId] : [clientId, bundleId]);
    }

    /// <summary>Keeps the key out of any log line that formats the settings.</summary>
    public override string ToString() => nameof(AppleSignInSettings);
}
