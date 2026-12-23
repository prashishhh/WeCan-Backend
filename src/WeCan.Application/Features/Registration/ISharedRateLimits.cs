namespace WeCan.Application.Features.Registration;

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
}

/// <summary>A named fixed-window limit. The window starts with the first counted request of a partition.</summary>
/// <param name="Name">A stable name that separates the counts of different limits.</param>
/// <param name="Permits">Requests allowed in one window.</param>
/// <param name="Window">Window length, at most one day.</param>
public sealed record SharedLimit(string Name, int Permits, TimeSpan Window);
