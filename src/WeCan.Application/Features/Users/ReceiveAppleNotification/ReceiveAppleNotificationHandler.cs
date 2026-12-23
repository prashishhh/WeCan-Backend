using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AppleNotifications;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Users.ReceiveAppleNotification;

/// <summary>
/// Acts on Apple's server-to-server notifications for Sign in with Apple. Apple sends them when a person stops using
/// Sign in with Apple for WeCan or deletes their Apple ID, and when they turn forwarding to their private relay
/// address on or off.
/// </summary>
/// <remarks>
/// <para>
/// Only a token that Apple signed for WeCan is acted on; anything else is rejected without a change. The Apple ID is
/// the only input, and the changes it can cause only end access: devices are signed out, a link is removed when
/// another way to sign in remains, or, for an account that the deleted Apple ID was the only way into, a deletion is
/// scheduled that the holder can still cancel within 30 days after resetting the password through the account's
/// address. Nothing here signs anyone in.
/// </para>
/// <para>
/// Forwarding changes need no action: email to a relay address that no longer forwards is simply not delivered.
/// </para>
/// </remarks>
public sealed class ReceiveAppleNotificationHandler(IAppleNotificationReader reader, IAppleIdentityChanges changes,
    SignInMethodNotices signInMethodNotices, DeletionNotices deletionNotices, TimeProvider clock)
{
    /// <summary>Checks the notification and applies it.</summary>
    /// <param name="command">The body Apple posted.</param>
    /// <param name="cancellationToken">Cancels the work before any change commits.</param>
    public async Task<ReceiveAppleNotificationResult> HandleAsync(ReceiveAppleNotificationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(command.Payload)
            || await reader.ReadAsync(command.Payload, cancellationToken) is not { } notification)
        {
            return ReceiveAppleNotificationResult.Rejected;
        }

        var now = clock.GetUtcNow();
        var change = notification.Type switch
        {
            AppleNotificationType.ConsentRevoked =>
                await changes.RevokeConsentAsync(notification.Subject, now, cancellationToken),
            AppleNotificationType.AppleIdDeleted =>
                await changes.RemoveAppleIdAsync(notification.Subject, now, cancellationToken),
            _ => null
        };

        // Committed: the notices go out even if Apple has stopped waiting for the answer.
        switch (change)
        {
            case AppleIdentityChange.Unlinked unlinked:
                await signInMethodNotices.SendAsync(unlinked.UserId, unlinked.Email, ExternalProvider.Apple,
                    linked: false, now);
                break;
            case AppleIdentityChange.DeletionScheduled scheduled:
                await deletionNotices.SendAsync(scheduled.UserId, scheduled.Email, DeletionNotice.AppleIdDeleted,
                    scheduled.DeletesAt, now);
                break;
        }

        return ReceiveAppleNotificationResult.Accepted;
    }
}
