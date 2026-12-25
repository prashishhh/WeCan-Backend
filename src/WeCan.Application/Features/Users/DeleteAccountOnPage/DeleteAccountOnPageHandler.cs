using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AccountPage;

namespace WeCan.Application.Features.Users.DeleteAccountOnPage;

/// <summary>
/// Schedules the deletion of an account from the account page, as Google Play requires outside the app. It works for
/// suspended and banned people too.
/// </summary>
/// <remarks>
/// The deletion is the one of the app: 30 days, every device signed out, Apple's access revoked, and an email. A
/// suspension or ban stays with the account, so keeping it later leads back to the restriction.
/// </remarks>
public sealed class DeleteAccountOnPageHandler(IAccountDeletions deletions, ScheduledDeletions scheduled,
    AccountPageOpening page, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="token">The proof from the page.</param>
    /// <param name="confirmed">Whether the person ticked that they understand.</param>
    /// <param name="cancellationToken">Cancels the request before it is saved.</param>
    public async Task<AccountPageResult> HandleAsync(string? token, bool confirmed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (await page.AcceptAsync(token, cancellationToken) is not { } account)
        {
            return new AccountPageResult.Expired();
        }

        if (!confirmed)
        {
            return await page.OpenAsync(account, cancellationToken) is { } visit
                ? new AccountPageResult.NotConfirmed(visit) : new AccountPageResult.Expired();
        }

        var now = clock.GetUtcNow();
        if (await deletions.RequestProvenAsync(account.UserId, account.CredentialStamp, now, cancellationToken)
            is not DeletionRequestOutcome.Scheduled deletion)
        {
            return new AccountPageResult.Expired();
        }

        await scheduled.FollowUpAsync(account.UserId, deletion, now);
        return new AccountPageResult.DeletionScheduled(deletion.DueAt);
    }
}
