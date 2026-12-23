using System.Buffers.Text;
using System.Security.Cryptography;

namespace WeCan.Domain.Features.Login;

/// <summary>
/// Rules for signed-in devices. Each successful sign-in starts one session; a session ends when it is signed out,
/// replaced, unused for <see cref="IdleLifetime"/> or older than <see cref="AbsoluteLifetime"/>.
/// </summary>
public static class DeviceSessions
{
    /// <summary>Live sessions one account may have. A further device must sign one of them out first.</summary>
    public const int MaxActive = 5;

    /// <summary>A session that has not refreshed its tokens for this long has ended.</summary>
    public static readonly TimeSpan IdleLifetime = TimeSpan.FromDays(30);

    /// <summary>A session ends this long after sign-in, however often it is used.</summary>
    public static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromDays(90);

    /// <summary>How long the choice of a device to sign out stays open after the password was accepted.</summary>
    public static readonly TimeSpan SelectionLifetime = TimeSpan.FromMinutes(5);

    /// <summary>How long an ended session is kept, for the account's own history, before cleanup removes it.</summary>
    public static readonly TimeSpan RetentionAfterEnd = TimeSpan.FromDays(30);

    /// <summary>Random bytes in a selection token. 32 bytes make guessing infeasible.</summary>
    public const int SelectionTokenBytes = 32;

    /// <summary>Returns a new random selection token as URL-safe base64 without padding.</summary>
    public static string NewSelectionToken() =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SelectionTokenBytes));

    /// <summary>Checks the unpadded base64url shape before any lookup.</summary>
    public static bool IsWellFormedSelectionToken(string? token) =>
        token is { Length: (SelectionTokenBytes * 8 + 5) / 6 }
        && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>
    /// How long a refresh token issued now may live: the idle lifetime, cut short so it never outlives the session.
    /// Returns null when the session has already ended.
    /// </summary>
    public static TimeSpan? RefreshLifetime(DateTimeOffset now, DateTimeOffset sessionExpiresAt)
    {
        var remaining = sessionExpiresAt - now;
        if (remaining <= TimeSpan.Zero)
        {
            return null;
        }

        return remaining < IdleLifetime ? remaining : IdleLifetime;
    }
}
