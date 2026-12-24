using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Users.ReactivateAccount;

/// <summary>
/// Reactivates a deactivated account when its holder, having just signed in, presses "Reactivate my account", then
/// signs the device in as usual.
/// </summary>
/// <remarks>
/// Signing in alone never reactivates an account: the choice is a single-use token valid five minutes, made only after
/// a correct password or provider sign-in, and refused once the password has changed since. The device then goes
/// through the usual admission, so the five-device limit and the new-device email apply.
/// </remarks>
public sealed class ReactivateAccountHandler(IAccountDeactivations deactivations, DeviceAdmission admission,
    DeactivationNotices notices, TimeProvider clock)
{
    /// <summary>Applies the choice and signs in.</summary>
    public async Task<SignInResult> HandleAsync(ReactivateAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Device);
        cancellationToken.ThrowIfCancellationRequested();
        if (!DeviceSessions.IsWellFormedSelectionToken(command.Token))
        {
            return new SignInResult.SelectionExpired();
        }

        var now = clock.GetUtcNow();
        if (await deactivations.ReactivateAsync(command.Token!, now, cancellationToken)
            is not ReactivationOutcome.Reactivated reactivated)
        {
            return new SignInResult.SelectionExpired();
        }

        // Committed: the notice goes out whatever the admission decides.
        await notices.SendAsync(reactivated.UserId, reactivated.Email, DeactivationNotice.Reactivated, now);
        return await admission.AdmitAsync(reactivated.UserId, command.Device, replacing: null,
            reactivated.CredentialStamp, cancellationToken);
    }
}
