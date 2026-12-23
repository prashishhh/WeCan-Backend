namespace WeCan.Domain.Features.Login;

/// <summary>
/// How many password attempts sign-in accepts. Both limits use a fixed window that starts with the first attempt
/// and are counted across every API server.
/// </summary>
/// <remarks>
/// The email limit counts every attempt for an address, right or wrong, and applies in the same way to addresses
/// that have no account. A locked address therefore reveals nothing about whether an account exists.
/// </remarks>
public static class LoginLimits
{
    /// <summary>Length of both windows.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    /// <summary>Attempts per email address in one window. The next attempt waits for the window to end.</summary>
    public const int AttemptsPerEmail = 10;

    /// <summary>Attempts per client network address in one window, whichever email addresses they use.</summary>
    public const int AttemptsPerAddress = 20;

    /// <summary>
    /// Longest password checked, in UTF-16 code units. Registration accepts at most 128 Unicode characters, which is
    /// at most 256 code units, so a longer value cannot match and is refused without spending work on it.
    /// </summary>
    public const int MaxPasswordLength = 256;
}
