using System.Security.Cryptography;

namespace WeCan.Domain.Features.Registration;

/// <summary>Rules for the six-digit verification codes sent by email or WhatsApp.</summary>
public static class OneTimeCode
{
    public const int Length = 6;
    /// <summary>Wrong guesses allowed for one code before it stops working.</summary>
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    /// <summary>Returns a uniformly random six-digit code, keeping leading zeros.</summary>
    public static string Generate() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Returns true only for exactly six ASCII digits. Leading zeros are significant.</summary>
    public static bool IsWellFormed(string? code) => code is { Length: Length } && code.All(char.IsAsciiDigit);
}
