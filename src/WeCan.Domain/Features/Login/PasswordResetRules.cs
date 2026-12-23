using System.Buffers.Text;
using System.Security.Cryptography;

namespace WeCan.Domain.Features.Login;

/// <summary>
/// Rules for resetting a forgotten password: a six-digit code sent to the account's own email address or phone
/// number, then a short-lived single-use reset token that sets the new password.
/// </summary>
/// <remarks>
/// Codes follow <see cref="Registration.OneTimeCode"/> for their shape and the guesses they allow, and share the
/// per-destination send limits of <see cref="Registration.SendQuota"/> with sign-up, so mixing the two flows never
/// sends more messages to one address or number.
/// </remarks>
public static class PasswordResetRules
{
    /// <summary>How long a reset code works after it is sent. Long enough for a slow email to arrive.</summary>
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    /// <summary>How long a reset token works after the code is accepted. It works once.</summary>
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Random bytes in each reset token. 32 bytes make guessing infeasible.</summary>
    public const int TokenByteLength = 32;

    /// <summary>Checks the unpadded base64url shape before looking up the exact keyed verifier.</summary>
    public static bool IsWellFormedToken(string? token) =>
        token is { Length: (TokenByteLength * 8 + 5) / 6 }
        && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>Returns a new random reset token as URL-safe base64 without padding.</summary>
    public static string GenerateToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenByteLength));
}
