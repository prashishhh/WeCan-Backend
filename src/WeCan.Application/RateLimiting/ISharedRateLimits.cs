namespace WeCan.Application.RateLimiting;

/// <summary>
/// Rate limits counted in the database, so every API server shares one count. They add to the per-server limits;
/// they never replace them.
/// </summary>
public interface ISharedRateLimits
{
    /// <summary>
    /// Counts one request against the limit for this partition. Returns null when the request is allowed, otherwise
    /// how long until the window resets. Only a keyed verifier of the partition is stored.
    /// </summary>
    Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition, CancellationToken cancellationToken);

    /// <summary>
    /// Counts one request like <see cref="TryAcquireAsync"/> and also reports the request's position in the window,
    /// for callers that act on how much of a limit is used.
    /// </summary>
    Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition, CancellationToken cancellationToken);

    /// <summary>
    /// Clears the count of the current window for this partition, so the next request starts a new window. Used
    /// only after the holder of an email address or phone number has proved control of it.
    /// </summary>
    Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken);
}

/// <summary>A named fixed-window limit. The window starts with the first counted request of a partition.</summary>
/// <param name="Name">A stable name that separates the counts of different limits.</param>
/// <param name="Permits">Requests allowed in one window.</param>
/// <param name="Window">Window length, at most one day.</param>
public sealed record SharedLimit(string Name, int Permits, TimeSpan Window);

/// <summary>The outcome of counting one request.</summary>
/// <param name="Count">
/// The request's position in the current window, starting at 1. Once the limit is passed the count stays at one
/// above the permits, so refused requests are not told apart.
/// </param>
/// <param name="RetryAfter">Null when the request is allowed, otherwise how long until the window resets.</param>
public sealed record SharedLimitUsage(int Count, TimeSpan? RetryAfter);
