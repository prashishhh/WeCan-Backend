using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace WeCan.Domain.Features.Login;

/// <summary>A sign-in provider that authenticates people for WeCan. WhatsApp is a delivery channel, not a provider.</summary>
public enum ExternalProvider
{
    /// <summary>Google accounts, through OpenID Connect.</summary>
    Google = 1,

    /// <summary>Apple accounts (Sign in with Apple), through OpenID Connect.</summary>
    Apple = 2
}

/// <summary>
/// Rules for signing in with Google or Apple: the short-lived ticket that carries a provider's answer back to the
/// authorization request that asked for it, and the one-time code that hands a provider sign-up to the app.
/// </summary>
/// <remarks>
/// <para>
/// A provider identity is the provider and its stable subject identifier, never an email address: accounts are
/// linked only through that pair (decision 0003). A provider address is used only when the provider marks it
/// verified, and even then it never links to an existing account.
/// </para>
/// <para>
/// The handoff code travels in a redirect to the app's registered return address, where another app on the device
/// could see it. It is therefore bound to the PKCE challenge of the authorization request (RFC 7636), so only the app
/// holding the matching verifier can redeem it, and it works once within two minutes.
/// </para>
/// </remarks>
public static class ExternalSignInRules
{
    /// <summary>How long a provider's answer may wait for its authorization request. It works once.</summary>
    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(5);

    /// <summary>How long the app has to redeem a sign-up handoff code. It works once.</summary>
    public static readonly TimeSpan HandoffLifetime = TimeSpan.FromMinutes(2);

    /// <summary>Random bytes in each ticket and handoff code. 32 bytes make guessing infeasible.</summary>
    public const int SecretByteLength = 32;

    /// <summary>The longest provider subject identifier accepted, as stored in <c>user_logins</c>.</summary>
    public const int MaxSubjectLength = 255;

    /// <summary>The name stored for a provider in <c>user_logins</c> and on drafts.</summary>
    public static string StoredName(ExternalProvider provider) => provider switch
    {
        ExternalProvider.Google => "Google",
        ExternalProvider.Apple => "Apple",
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };

    /// <summary>
    /// Checks a provider subject identifier: present, at most 255 characters and printable ASCII, as Google and Apple
    /// issue them. Anything else is refused rather than stored.
    /// </summary>
    public static bool IsValidSubject(string? subject) =>
        subject is { Length: > 0 and <= MaxSubjectLength } && subject.All(c => c is > ' ' and <= '~');

    /// <summary>Returns a new random ticket or handoff code as URL-safe base64 without padding.</summary>
    public static string GenerateSecret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SecretByteLength));

    /// <summary>Checks the unpadded base64url shape of a ticket or handoff code before any lookup.</summary>
    public static bool IsWellFormedSecret(string? secret) =>
        secret is { Length: (SecretByteLength * 8 + 5) / 6 } && secret.All(IsBase64UrlCharacter);

    /// <summary>
    /// Checks a PKCE S256 code challenge: the unpadded base64url form of a SHA-256 digest, so 43 characters.
    /// </summary>
    public static bool IsWellFormedCodeChallenge(string? challenge) =>
        challenge is { Length: 43 } && challenge.All(IsBase64UrlCharacter);

    /// <summary>
    /// Checks a PKCE code verifier against an S256 challenge in fixed time. The verifier must have the RFC 7636 form:
    /// 43 to 128 characters of letters, digits and <c>-._~</c>.
    /// </summary>
    public static bool VerifierMatches(string? verifier, string challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        if (verifier is not { Length: >= 43 and <= 128 }
            || !verifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~')
            || !IsWellFormedCodeChallenge(challenge))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(challenge));
    }

    private static bool IsBase64UrlCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
}
