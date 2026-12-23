namespace WeCan.Domain.Features.Registration;

/// <summary>
/// Rules for the client-chosen <c>Idempotency-Key</c> that makes a retried send return the first result instead of
/// sending another code.
/// </summary>
public static class IdempotencyKey
{
    public const int MaxLength = 128;

    /// <summary>How long a completed result is replayed for the same key.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    /// <summary>
    /// After this long, an unfinished claim is treated as abandoned, for example after a crash, and may be retried.
    /// </summary>
    public static readonly TimeSpan AbandonedAfter = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Returns true for 1 to 128 characters of ASCII letters, digits, hyphens and underscores, which covers UUIDs.
    /// </summary>
    public static bool IsWellFormed(string? key) =>
        key is { Length: > 0 and <= MaxLength } && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
