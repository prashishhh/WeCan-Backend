using WeCan.Application.Features.Login.SignIn;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.Sessions;

/// <summary>
/// Starts a device session for an account whose sign-in was accepted, or, at the five-device limit, offers the
/// choice of a device to sign out. Shared by password sign-in and the device choice that may follow it.
/// </summary>
public sealed class DeviceAdmission(IDeviceSessions sessions, ILoginEvents events, TimeProvider clock)
{
    /// <summary>Admits the device and records the outcome.</summary>
    /// <param name="userId">The account, already authenticated.</param>
    /// <param name="device">The client, scopes and device kind of the request.</param>
    /// <param name="replacing">A session to sign out in the same step, or null.</param>
    /// <param name="cancellationToken">Cancels the admission.</param>
    public async Task<SignInResult> AdmitAsync(Guid userId, SignInDevice device, Guid? replacing,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var now = clock.GetUtcNow();
        var admitted = await sessions.AdmitAsync(new NewSession(userId, device.ClientId, device.Scopes, device.Label,
            now, replacing), cancellationToken);
        switch (admitted)
        {
            case SessionAdmission.Admitted session:
                await events.RecordAsync(LoginEvents.Succeeded, userId, now, cancellationToken);
                return new SignInResult.SignedIn(userId, session.SessionId, session.AuthorizationId);
            case SessionAdmission.LimitReached full:
                var token = DeviceSessions.NewSelectionToken();
                await sessions.CreateSelectionAsync(userId, token, now, now + DeviceSessions.SelectionLifetime,
                    cancellationToken);
                await events.RecordAsync(LoginEvents.DeviceLimitReached, userId, now, cancellationToken);
                return new SignInResult.DeviceLimitReached(token, full.Sessions);
            case SessionAdmission.AccountUnavailable:
                await events.RecordAsync(LoginEvents.Refused, userId, now, cancellationToken);
                return new SignInResult.AccountUnavailable();
            default:
                throw new InvalidOperationException("Unexpected session admission.");
        }
    }
}
