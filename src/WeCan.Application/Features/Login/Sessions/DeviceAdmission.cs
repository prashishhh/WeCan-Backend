using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Login.Sessions;

/// <summary>
/// Starts a device session for an account whose sign-in was accepted, or, at the five-device limit, offers the
/// choice of a device to sign out. Shared by password sign-in and the device choice that may follow it.
/// </summary>
/// <remarks>
/// <para>
/// An account pending deletion is never admitted. Instead the person is offered a single-use choice to keep the
/// account, because signing in alone must never cancel a deletion. A deactivated account is offered the choice to
/// reactivate it in the same way.
/// </para>
/// <para>
/// Each new session is announced to the account's confirmed email address once it is committed. The address is read
/// before the session starts, so a failed lookup leaves nothing half done; a failed send never affects the sign-in.
/// </para>
/// </remarks>
public sealed class DeviceAdmission(IDeviceSessions sessions, ILoginEvents events, IAccountEmails emails,
    INewDeviceEmailSender newDeviceEmails, IAccountDeletions deletions, IAccountDeactivations deactivations,
    AccountPageOpening accountPage, TimeProvider clock)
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
                if (await deletions.FindPendingAsync(userId, now, cancellationToken) is { } deletesAt)
                {
                    var choice = DeviceSessions.NewSelectionToken();
                    await deletions.CreateCancelChoiceAsync(userId, choice, credentialStamp, now,
                        now + AccountDeletionRules.CancelChoiceLifetime, cancellationToken);
                    return new SignInResult.DeletionPending(choice, deletesAt);
                }

                if (await deactivations.IsDeactivatedAsync(userId, cancellationToken))
                {
                    var choice = DeviceSessions.NewSelectionToken();
                    await deactivations.CreateReactivationChoiceAsync(userId, choice, credentialStamp, now,
                        now + AccountDeactivationRules.ReactivationChoiceLifetime, cancellationToken);
                    return new SignInResult.Deactivated(choice);
                }

                return await RefuseAsync(userId, credentialStamp, cancellationToken);
            default:
                throw new InvalidOperationException("Unexpected session admission.");
        }
    }

    /// <summary>
    /// Refuses an account that may not sign in, after its password or provider was accepted. A suspended or banned person
    /// gets the account page, which explains the decision and takes an appeal or a deletion request.
    /// </summary>
    public async Task<SignInResult> RefuseAsync(Guid userId, string? credentialStamp,
        CancellationToken cancellationToken)
    {
        await events.RecordAsync(LoginEvents.Refused, userId, clock.GetUtcNow(), cancellationToken);
        return await accountPage.OpenAsync(new ProvenAccount(userId, credentialStamp), cancellationToken)
            is { Standing.Restriction: not null } visit
            ? new SignInResult.Restricted(visit) : new SignInResult.AccountUnavailable();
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
