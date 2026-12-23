using WeCan.Application.Features.Login.SignIn;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.Sessions;

/// <summary>
/// Starts a device session for an account whose sign-in was accepted, or, at the five-device limit, offers the
/// choice of a device to sign out. Shared by password sign-in and the device choice that may follow it.
/// </summary>
/// <remarks>
/// Each new session is announced to the account's confirmed email address once it is committed. The address is read
/// before the session starts, so a failed lookup leaves nothing half done; a failed send never affects the sign-in.
/// </remarks>
public sealed class DeviceAdmission(IDeviceSessions sessions, ILoginEvents events, IAccountEmails emails,
    INewDeviceEmailSender newDeviceEmails, TimeProvider clock)
{
    /// <summary>Admits the device and records the outcome.</summary>
    /// <param name="userId">The account, already authenticated.</param>
    /// <param name="device">The client, scopes and device kind of the request.</param>
    /// <param name="replacing">A session to sign out in the same step, or null.</param>
    /// <param name="credentialStamp">
    /// The account's security stamp read with the password. The session starts only while it is unchanged.
    /// </param>
    /// <param name="cancellationToken">Cancels the admission.</param>
    public async Task<SignInResult> AdmitAsync(Guid userId, SignInDevice device, Guid? replacing,
        string? credentialStamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var now = clock.GetUtcNow();
        var email = await emails.FindConfirmedAsync(userId, cancellationToken);
        var admitted = await sessions.AdmitAsync(new NewSession(userId, device.ClientId, device.Scopes, device.Label,
            now, replacing, credentialStamp), cancellationToken);
        switch (admitted)
        {
            case SessionAdmission.Admitted session:
                await events.RecordAsync(LoginEvents.Succeeded, userId, now, cancellationToken);
                await NotifyAsync(userId, email, device.Label, now);
                return new SignInResult.SignedIn(userId, session.SessionId, session.AuthorizationId);
            case SessionAdmission.LimitReached full:
                var token = DeviceSessions.NewSelectionToken();
                await sessions.CreateSelectionAsync(userId, token, now, now + DeviceSessions.SelectionLifetime,
                    credentialStamp, cancellationToken);
                await events.RecordAsync(LoginEvents.DeviceLimitReached, userId, now, cancellationToken);
                return new SignInResult.DeviceLimitReached(token, full.Sessions);
            case SessionAdmission.CredentialsChanged:
                // The password was reset after it was checked, so it is no longer the account's password.
                await events.RecordAsync(LoginEvents.Failed, userId, now, cancellationToken);
                return new SignInResult.InvalidCredentials();
            case SessionAdmission.AccountUnavailable:
                await events.RecordAsync(LoginEvents.Refused, userId, now, cancellationToken);
                return new SignInResult.AccountUnavailable();
            default:
                throw new InvalidOperationException("Unexpected session admission.");
        }
    }

    // The session is committed, so the notice goes out even if the browser has gone; a failure is only not recorded.
    private async Task NotifyAsync(Guid userId, string? email, string deviceLabel, DateTimeOffset now)
    {
        if (email is not null
            && await newDeviceEmails.SendNewDeviceAsync(email, deviceLabel, now, CancellationToken.None))
        {
            await events.RecordAsync(LoginEvents.NewDeviceNotified, userId, now, CancellationToken.None);
        }
    }
}
