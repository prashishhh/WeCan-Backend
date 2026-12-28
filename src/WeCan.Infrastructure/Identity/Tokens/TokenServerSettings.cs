using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace WeCan.Infrastructure.Identity.Tokens;

/// <summary>
/// Validated configuration of the WeCan authorization server, read from the <c>TokenServer</c> section.
/// </summary>
/// <remarks>
/// Every value is checked when the API starts, so a missing or unsafe setting stops startup instead of producing a
/// server that issues weak or misdirected tokens.
/// </remarks>
internal sealed class TokenServerSettings
{
    /// <summary>The client identifier of the WeCan mobile app, a public client without a secret.</summary>
    public const string AppClientId = "wecan-app";

    /// <summary>
    /// Scope granting read access to the caller's own profile. Matches the API policy name
    /// <c>Policies.ReadOwnProfile</c>, which a test keeps in step.
    /// </summary>
    public const string ProfileReadScope = "profile:read";

    /// <summary>
    /// Scope allowing the caller to list and sign out the devices of their own account. Matches the API policy name
    /// <c>Policies.ManageOwnSessions</c>, which a test keeps in step.
    /// </summary>
    public const string ManageSessionsScope = "sessions:manage";

    /// <summary>
    /// Scope allowing the caller to see and remove the Google and Apple sign-ins linked to their own account. Matches
    /// the API policy name <c>Policies.ManageOwnSignInMethods</c>, which a test keeps in step.
    /// </summary>
    public const string ManageSignInMethodsScope = "sign-in-methods:manage";

    /// <summary>
    /// Scope allowing the caller to delete their own account. Matches the API policy name
    /// <c>Policies.DeleteOwnAccount</c>, which a test keeps in step.
    /// </summary>
    public const string DeleteAccountScope = "account:delete";

    /// <summary>
    /// Scope allowing the caller to deactivate their own account. Matches the API policy name
    /// <c>Policies.DeactivateOwnAccount</c>, which a test keeps in step.
    /// </summary>
    public const string DeactivateAccountScope = "account:deactivate";

    /// <summary>
    /// Scope allowing the caller to change their own display name and username. Matches the API policy name
    /// <c>Policies.EditOwnProfile</c>, which a test keeps in step.
    /// </summary>
    public const string EditProfileScope = "profile:edit";

    /// <summary>
    /// Scope allowing the caller to use Discovery as their own account. Matches the API policy name
    /// <c>Policies.UseDiscovery</c>, which a test keeps in step.
    /// </summary>
    public const string UseDiscoveryScope = "discovery:use";

    /// <summary>
    /// Scope allowing the caller to read and write in their own chats and to receive live signals. Matches the API policy
    /// name <c>Policies.UseChat</c>, which a test keeps in step.
    /// </summary>
    public const string UseChatScope = "chat:use";

    /// <summary>
    /// Scope allowing the caller to manage their own fitness band and what it brought. Matches the API policy name
    /// <c>Policies.UseBand</c>.
    /// </summary>
    public const string UseBandScope = "band:use";

    // RSA keys shorter than this are refused. 3072 bits gives security beyond 2030 per NIST SP 800-57.
    private const int MinimumKeyBits = 3072;

    private TokenServerSettings(Uri issuer, string audience, IReadOnlyList<Uri> redirectUris, RsaSecurityKey signingKey,
        RsaSecurityKey encryptionKey)
    {
        Issuer = issuer;
        Audience = audience;
        RedirectUris = redirectUris;
        SigningKey = signingKey;
        EncryptionKey = encryptionKey;
    }

    /// <summary>Public origin of the authorization server, such as <c>https://auth.wecan.example</c>.</summary>
    public Uri Issuer { get; }

    /// <summary>Audience written into access tokens: the identifier of the WeCan API.</summary>
    public string Audience { get; }

    /// <summary>The exact addresses the app may receive authorization codes at.</summary>
    public IReadOnlyList<Uri> RedirectUris { get; }

    /// <summary>Private key that signs access tokens. Its public half is published for validation.</summary>
    public RsaSecurityKey SigningKey { get; }

    /// <summary>Private key that encrypts authorization codes and refresh tokens, which only this server reads.</summary>
    public RsaSecurityKey EncryptionKey { get; }

    /// <summary>Reads and validates the settings.</summary>
    /// <param name="section">The <c>TokenServer</c> configuration section.</param>
    /// <param name="audience">The API audience, shared with access token validation.</param>
    /// <param name="development">
    /// Whether the host runs in Development, the only environment where a plain-HTTP loopback issuer is accepted.
    /// </param>
    /// <exception cref="InvalidOperationException">A setting is missing or unsafe.</exception>
    public static TokenServerSettings Read(IConfigurationSection section, string? audience, bool development)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (string.IsNullOrWhiteSpace(audience))
        {
            throw new InvalidOperationException("Configure Authentication:Audience for the token server.");
        }

        if (!Uri.TryCreate(section["Issuer"], UriKind.Absolute, out var issuer)
            || !string.IsNullOrEmpty(issuer.UserInfo) || !string.IsNullOrEmpty(issuer.Query)
            || !string.IsNullOrEmpty(issuer.Fragment) || issuer.AbsolutePath != "/"
            || !(issuer.Scheme == Uri.UriSchemeHttps || (development && issuer.IsLoopback
                && issuer.Scheme == Uri.UriSchemeHttp)))
        {
            throw new InvalidOperationException(
                "TokenServer:Issuer must be an HTTPS origin without a path, such as https://auth.wecan.example.");
        }

        var redirects = (section["RedirectUris"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ParseRedirect).ToArray();
        if (redirects.Length == 0)
        {
            throw new InvalidOperationException("Configure TokenServer:RedirectUris with the app's return address.");
        }

        var signing = ReadKey(section["SigningKeyPath"], "SigningKeyPath");
        var encryption = ReadKey(section["EncryptionKeyPath"], "EncryptionKeyPath");
        if (signing.Rsa.ExportParameters(false).Modulus!.AsSpan()
            .SequenceEqual(encryption.Rsa.ExportParameters(false).Modulus))
        {
            throw new InvalidOperationException("TokenServer signing and encryption keys must be different keys.");
        }

        return new TokenServerSettings(issuer, audience, redirects, signing, encryption);
    }

    // Native app redirects per RFC 8252: a private-use scheme such as com.wecan.app:/oauth/callback, an HTTPS
    // app link, or a loopback address for development tools. Plain HTTP to another host and fragments are refused.
    private static Uri ParseRedirect(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.Scheme is "javascript" or "data" or "file"
            || (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback))
        {
            throw new InvalidOperationException(
                "TokenServer:RedirectUris holds an address that is not an absolute app, HTTPS or loopback URI.");
        }

        return uri;
    }

    private static RsaSecurityKey ReadKey(string? path, string name)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new InvalidOperationException($"Configure TokenServer:{name} with the path of a PEM private key.");
        }

        var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(File.ReadAllText(path));
            // A public key alone imports without error; signing or decrypting needs the private part.
            rsa.ExportParameters(includePrivateParameters: true);
        }
        catch (Exception failure) when (failure is ArgumentException or CryptographicException)
        {
            rsa.Dispose();
            throw new InvalidOperationException($"TokenServer:{name} is not an RSA private key in PEM format.", failure);
        }

        if (rsa.KeySize < MinimumKeyBits)
        {
            rsa.Dispose();
            throw new InvalidOperationException($"TokenServer:{name} must be an RSA key of at least {MinimumKeyBits} bits.");
        }

        // The key identifier is derived from the public key, so every server holding the same key publishes the same
        // identifier and validators can match tokens to keys across a rotation.
        var key = new RsaSecurityKey(rsa);
        key.KeyId = Base64UrlEncoder.Encode(key.ComputeJwkThumbprint());
        return key;
    }
}
