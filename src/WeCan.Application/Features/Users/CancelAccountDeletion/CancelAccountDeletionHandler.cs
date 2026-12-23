using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Users.CancelAccountDeletion;

/// <summary>
/// Cancels a pending deletion when the holder chooses to keep the account on the sign-in page, then continues the
/// sign-in that led there.
/// </summary>
/// <remarks>
/// Signing in alone never cancels a deletion (registration requirements, section 7): the page shows the deletion date
/// and the holder must choose to keep the account. The choice proves a correct sign-in within the last five minutes
/// and works once. The account becomes active again, the device is admitted like any sign-in, with the five-device
/// limit and the new-device email, and the account's email gets a notice.
/// </remarks>
public sealed class CancelAccountDeletionHandler(IAccountDeletions deletions, DeviceAdmission admission,
    DeletionNotices notices, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<SignInResult> HandleAsync(CancelAccountDeletionCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Device);
        cancellationToken.ThrowIfCancellationRequested();
        if (!DeviceSessions.IsWellFormedSelectionToken(command.Token))
        {
            return new SignInResult.SelectionExpired();
        }

        var now = clock.GetUtcNow();
        if (await deletions.CancelAsync(command.Token!, now, cancellationToken)
            is not DeletionCancelOutcome.Cancelled cancelled)
        {
            return new SignInResult.SelectionExpired();
        }

        // Committed: the notice goes out whatever the admission decides.
        await notices.SendAsync(cancelled.UserId, cancelled.Email, DeletionNotice.Cancelled, now, now);
        return await admission.AdmitAsync(cancelled.UserId, command.Device, replacing: null,
            cancelled.CredentialStamp, cancellationToken);
    }
}
