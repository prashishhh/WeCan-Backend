using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace WeCan.Domain.Features.Staff;

/// <summary>The six-digit codes of an authenticator app: TOTP (RFC 6238) with SHA-1 and steps of 30 seconds.</summary>
/// <remarks>
/// These are the only settings that every common authenticator app supports. A code is accepted one step early or late,
/// because phone clocks drift. Every accepted step is stored, and only a later one is accepted afterwards, so a code
/// that somebody watched being typed does not work a second time.
/// </remarks>
public static class AuthenticatorCode
{
    /// <summary>Random bytes in a secret, the size that RFC 4226 recommends.</summary>
    public const int SecretByteLength = 20;

    /// <summary>Digits in a code.</summary>
    public const int Digits = 6;

    private const int StepSeconds = 30;
    private const int Drift = 1;
    private const string Base32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>A new random secret, shared by the server and one authenticator app.</summary>
    public static byte[] GenerateSecret() => RandomNumberGenerator.GetBytes(SecretByteLength);

    /// <summary>
    /// The time step whose code this is, or null when it is wrong, outside the accepted steps, or not later than
    /// <paramref name="lastStep"/>.
    /// </summary>
    /// <param name="secret">The shared secret.</param>
    /// <param name="code">What the person typed. A space in the middle, as most apps show it, is accepted.</param>
    /// <param name="now">The time of the attempt.</param>
    /// <param name="lastStep">The step of the last accepted code.</param>
    public static long? Match(ReadOnlySpan<byte> secret, string? code, DateTimeOffset now, long? lastStep)
    {
        if (Clean(code) is not { } typed)
        {
            return null;
        }

        var given = Encoding.ASCII.GetBytes(typed);
        var current = now.ToUnixTimeSeconds() / StepSeconds;
        long? match = null;
        for (var step = current - Drift; step <= current + Drift; step++)
        {
            // Every step is compared, so the time taken does not tell which one was close.
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(At(secret, step)), given)
                && step > (lastStep ?? long.MinValue))
            {
                match = step;
            }
        }

        return match;
    }

    /// <summary>The code of the step that holds this moment.</summary>
    public static string At(ReadOnlySpan<byte> secret, DateTimeOffset moment) =>
        At(secret, moment.ToUnixTimeSeconds() / StepSeconds);

    /// <summary>The secret as people type it into an app that cannot scan: Base32 without padding (RFC 4648).</summary>
    public static string ToText(ReadOnlySpan<byte> secret)
    {
        var text = new StringBuilder();
        var bits = 0;
        var held = 0;
        foreach (var value in secret)
        {
            held = (held << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                text.Append(Base32[(held >> bits) & 31]);
            }

            held &= (1 << bits) - 1;
        }

        if (bits > 0)
        {
            text.Append(Base32[(held << (5 - bits)) & 31]);
        }

        return text.ToString();
    }

    /// <summary>The address that the dashboard shows as a QR code for the authenticator app.</summary>
    /// <param name="secret">The shared secret.</param>
    /// <param name="email">The person's staff email address, which labels the entry in the app.</param>
    public static string SetupAddress(ReadOnlySpan<byte> secret, string email)
    {
        ArgumentException.ThrowIfNullOrEmpty(email);
        return $"otpauth://totp/WeCan%20Staff:{Uri.EscapeDataString(email)}?secret={ToText(secret)}&issuer=WeCan%20Staff";
    }

    private static string? Clean(string? code)
    {
        var typed = code?.Replace(" ", "", StringComparison.Ordinal);
        return typed is { Length: Digits } && typed.All(char.IsAsciiDigit) ? typed : null;
    }

    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "RFC 6238 with SHA-1 is what authenticator apps support. HMAC does not need collision resistance.")]
    private static string At(ReadOnlySpan<byte> secret, long step)
    {
        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(secret, counter, hash);
        var offset = hash[^1] & 0x0F;
        var number = BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & int.MaxValue;
        return (number % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }
}
