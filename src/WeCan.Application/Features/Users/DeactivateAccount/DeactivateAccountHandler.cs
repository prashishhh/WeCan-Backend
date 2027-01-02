using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.DeactivateAccount;

/// <summary>Deactivates the caller's own account: hidden and signed out everywhere, with nothing removed.</summary>
/// <remarks>
/// <para>
/// The calling session must have signed in or been confirmed within the last ten minutes, as for deleting
/// the account, so a stolen access or refresh token of an older session cannot lock its holder out.
/// </para>
/// <para>
/// Every device is signed out in the same transaction. The username, contacts, sign-in methods and profile stay, so
/// nobody else can take them, and the holder reactivates the account by signing in and choosing to. The account's
/// email gets a notice after the commit; a failed send never undoes the change.
/// </para>
/// </remarks>
public sealed class DeactivateAccountHandler(ICurrentCaller caller, IAccountDeactivations deactivations,
    DeactivationNotices notices, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<DeactivateAccountResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new DeactivateAccountResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        switch (await deactivations.DeactivateAsync(account.UserId, account.SessionId,
                    now - AccountDeactivationRules.RecentSignIn, now, cancellationToken))
        {
            case DeactivationOutcome.Deactivated deactivated:
                // Committed: the notice goes out even if the app has gone.
                await notices.SendAsync(account.UserId, deactivated.Email, DeactivationNotice.Deactivated, now);
                return new DeactivateAccountResult.Deactivated();
            case DeactivationOutcome.SignInTooOld:
                return new DeactivateAccountResult.RecentSignInRequired();
            case DeactivationOutcome.Unavailable:
                return new DeactivateAccountResult.Forbidden();
            default:
                throw new InvalidOperationException("Unexpected deactivation outcome.");
        }
    }
}
