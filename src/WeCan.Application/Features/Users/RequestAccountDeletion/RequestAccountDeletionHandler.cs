using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.RequestAccountDeletion;

/// <summary>Schedules the deletion of the caller's own account, as App Store guideline 5.1.1(v) requires.</summary>
/// <remarks>
/// <para>
/// Deleting an account is the most sensitive change a holder can make, so the calling session must have signed in
/// within the last ten minutes; an older session is asked to sign in again. A stolen access or refresh token of an
/// older session cannot delete the account.
/// </para>
/// <para>
/// The account is hidden at once and every device is signed out in the same transaction. The holder has 30 days to
/// sign in and cancel. Then WeCan's access to a linked Apple ID is revoked with Apple, and the account's email gets a
/// notice with the date. Both happen after the commit and never undo the request when they fail.
/// </para>
/// </remarks>
public sealed class RequestAccountDeletionHandler(ICurrentCaller caller, IAccountDeletions deletions,
    IAppleAccessRevocation apple, DeletionNotices notices, IAccountEvents events, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<RequestAccountDeletionResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new RequestAccountDeletionResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        switch (await deletions.RequestAsync(account.UserId, account.SessionId,
                    now - AccountDeletionRules.RecentSignIn, now, cancellationToken))
        {
            case DeletionRequestOutcome.Scheduled scheduled:
                // Committed: the rest runs even if the app has gone, and never undoes the request.
                var revocation = await apple.RevokeAsync(account.UserId, CancellationToken.None);
                if (revocation == AppleRevocation.Revoked)
                {
                    await events.RecordAsync(AccountEvents.AppleAccessRevoked, account.UserId, now,
                        CancellationToken.None);
                }

                await notices.SendAsync(account.UserId, scheduled.Email, DeletionNotice.Requested, scheduled.DueAt,
                    now);
                return new RequestAccountDeletionResult.Scheduled(scheduled.DueAt, revocation);
            case DeletionRequestOutcome.SignInTooOld:
                return new RequestAccountDeletionResult.RecentSignInRequired();
            case DeletionRequestOutcome.Unavailable:
                return new RequestAccountDeletionResult.Forbidden();
            default:
                throw new InvalidOperationException("Unexpected deletion request outcome.");
        }
    }
}
