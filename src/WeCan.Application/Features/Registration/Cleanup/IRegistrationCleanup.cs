using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.Cleanup;

/// <summary>When registration cleanup runs.</summary>
public static class RegistrationCleanupSchedule
{
    /// <summary>The time between two cleanup passes.</summary>
    public static TimeSpan Interval => RegistrationRetention.Interval;
}

/// <summary>Removes registration records whose retention period has ended.</summary>
public interface IRegistrationCleanup
{
    /// <summary>
    /// Runs one cleanup pass. Returns null without removing anything when another server is already running one.
    /// Live drafts, their codes and credentials, and send history inside the quota window are never removed.
    /// </summary>
    Task<CleanupReport?> PurgeAsync(CancellationToken cancellationToken);
}

/// <summary>How many records one pass removed, by kind. Contains no identifiers.</summary>
public sealed record CleanupReport(int Drafts, int Tokens, int Challenges, int Sends, int IdempotencyRecords,
    int SecurityEvents, int RateLimitWindows, int SignInTickets, int Handoffs, int LinkOffers,
    int DeletionCancelChoices, int UnlinkedAppleTokens, int ReactivationChoices, int AccountPageVisits);
