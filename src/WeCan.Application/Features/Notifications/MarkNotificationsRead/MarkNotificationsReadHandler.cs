using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Notifications.MarkNotificationsRead;

/// <summary>Marks the caller's notifications as read, up to the newest one the app has shown.</summary>
public sealed class MarkNotificationsReadHandler(ICurrentCaller caller, INotifications notifications,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="until">The time of the newest notification to mark. Newer ones stay unread.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(DateTimeOffset? until, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        if (until is not { } time)
        {
            return new Refusal.Invalid("until");
        }

        return await notifications.MarkAllReadAsync(account.UserId, time, clock.GetUtcNow(), cancellationToken)
            ? null
            : new Refusal.NotEligible();
    }
}
