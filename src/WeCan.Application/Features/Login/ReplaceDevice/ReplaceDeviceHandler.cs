using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.ReplaceDevice;

/// <summary>
/// Signs out the device a person chose and signs in the new one, in one step under the account's lock.
/// </summary>
/// <remarks>
/// The selection token proves the password was accepted within the last few minutes. It works once: a second use,
/// even with a different choice, is refused. If the chosen device has meanwhile ended on its own and a slot is free,
/// the new device is still admitted; if the account is full again, a fresh choice is offered.
/// </remarks>
public sealed class ReplaceDeviceHandler(IDeviceSessions sessions, DeviceAdmission admission, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<SignInResult> HandleAsync(ReplaceDeviceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Device);
        cancellationToken.ThrowIfCancellationRequested();
        if (!DeviceSessions.IsWellFormedSelectionToken(command.SelectionToken)
            || command.SessionToSignOut is not { } chosen || chosen == Guid.Empty)
        {
            return new SignInResult.SelectionExpired();
        }

        var selection = await sessions.ConsumeSelectionAsync(command.SelectionToken!, clock.GetUtcNow(),
            cancellationToken);
        return selection is not null
            ? await admission.AdmitAsync(selection.UserId, command.Device, chosen, selection.CredentialStamp,
                cancellationToken)
            : new SignInResult.SelectionExpired();
    }
}
