namespace WeCan.Application.Features.Login.Cleanup;

/// <summary>When session cleanup runs.</summary>
public static class SessionCleanupSchedule
{
    /// <summary>The time between two cleanup passes.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);
}

/// <summary>
/// Removes ended sessions, used selections, expired confirmations, expired password reset tokens and token
/// server entries whose retention has ended.
/// </summary>
public interface ISessionCleanup
{
    /// <summary>
    /// Runs one cleanup pass. Live sessions, their authorizations and their valid tokens are never removed.
    /// </summary>
    Task<SessionCleanupReport> PurgeAsync(CancellationToken cancellationToken);
}

/// <summary>How many records one pass removed, by kind. Contains no identifiers.</summary>
public sealed record SessionCleanupReport(long Sessions, long Selections, long Confirmations, long ResetTokens,
    long Tokens, long Authorizations);
