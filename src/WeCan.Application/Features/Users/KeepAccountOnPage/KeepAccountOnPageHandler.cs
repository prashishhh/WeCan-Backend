using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AccountPage;

namespace WeCan.Application.Features.Users.KeepAccountOnPage;

/// <summary>
/// Cancels a requested deletion from the account page. It signs nobody in: a person without a restriction signs in from
/// the app afterwards.
/// </summary>
public sealed class KeepAccountOnPageHandler(IAccountDeletions deletions, IAccountPageVisits visits,
    AccountPageOpening page, DeletionNotices notices, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<AccountPageResult> HandleAsync(string? token, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        if (await page.AcceptAsync(token, cancellationToken) is not { } account
            || await deletions.CancelProvenAsync(account.UserId, account.CredentialStamp, now, cancellationToken)
                is not DeletionCancelOutcome.Cancelled cancelled)
        {
            return new AccountPageResult.Expired();
        }

        await notices.SendAsync(cancelled.UserId, cancelled.Email, DeletionNotice.Cancelled, now, now);
        var standing = await visits.FindStandingAsync(account.UserId, cancellationToken);
        return new AccountPageResult.Kept(standing?.Restriction is not null);
    }
}
