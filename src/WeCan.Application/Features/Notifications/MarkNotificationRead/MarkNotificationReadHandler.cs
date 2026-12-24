using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Notifications.MarkNotificationRead;

/// <summary>Marks one of the caller's notifications as read.</summary>
public sealed class MarkNotificationReadHandler(ICurrentCaller caller, INotifications notifications,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="notificationId">The notification.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<MarkNotificationReadResult> HandleAsync(Guid notificationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new MarkNotificationReadResult.Forbidden();
        }

        return await notifications.MarkReadAsync(account.UserId, notificationId, clock.GetUtcNow(), cancellationToken)
            switch
        {
            NotificationReading.Done => new MarkNotificationReadResult.Marked(),
            NotificationReading.NotFound => new MarkNotificationReadResult.NotFound(),
            NotificationReading.NotEligible => new MarkNotificationReadResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected read outcome.")
        };
    }
}
