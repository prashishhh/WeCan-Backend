using WeCan.Application.Features.Users.AccountDeletion;

namespace WeCan.Application.Features.Users.CompleteAccountDeletions;

/// <summary>When the deletion job runs and how much one pass does.</summary>
public static class AccountDeletionSchedule
{
    /// <summary>The time between two passes.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    /// <summary>The most deletions one pass completes. The next pass continues with the rest.</summary>
    public const int BatchSize = 100;
}

/// <summary>
/// Completes the deletions whose 30-day window has closed, then sends each holder a final notice. Run by the deletion
/// job; not reachable over HTTP.
/// </summary>
/// <remarks>
/// Each account is completed in its own transaction, so one failure never holds back the others. The final notice
/// goes to the address the account had; the address is not kept anywhere once the notice is handed to the provider.
/// </remarks>
public sealed class CompleteAccountDeletionsHandler(IAccountDeletions deletions, DeletionNotices notices,
    TimeProvider clock)
{
    /// <summary>Runs one pass and returns how many deletions it completed.</summary>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var completed = await deletions.CompleteDueAsync(now, AccountDeletionSchedule.BatchSize, cancellationToken);
        foreach (var deletion in completed)
        {
            await notices.SendAsync(deletion.UserId, deletion.Email, DeletionNotice.Completed, now, now);
        }

        return completed.Count;
    }
}
