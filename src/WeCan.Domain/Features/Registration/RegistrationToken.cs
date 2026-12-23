using System.Buffers.Text;
using System.Security.Cryptography;

namespace WeCan.Domain.Features.Registration;

/// <summary>
/// Rules for the opaque bearer credential that lets a verified person continue one registration draft.
/// </summary>
/// <remarks>
/// The token is valid only on registration steps and never as an application access token. Only a keyed verifier
/// of it is stored.
/// </remarks>
public static class RegistrationToken
{
    /// <summary>Random bytes in each token. 32 bytes make guessing infeasible.</summary>
    public const int ByteLength = 32;

    /// <summary>Longest time a token stays usable after issue.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    /// <summary>Returns a new random token as URL-safe base64 without padding.</summary>
    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteLength));

    /// <summary>
    /// Returns when a token issued now stops working: 30 minutes after issue, or earlier when the draft expires first.
    /// </summary>
    public static DateTimeOffset ExpiresAt(DateTimeOffset issuedAt, DateTimeOffset draftExpiresAt) =>
        draftExpiresAt < issuedAt + Lifetime ? draftExpiresAt : issuedAt + Lifetime;
}
