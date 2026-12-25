using WeCan.Application.Features.Notifications.NotificationList;

namespace WeCan.Application.Features.Notifications.DispatchEvents;

/// <summary>Turns every waiting event into its notification, in batches.</summary>
public sealed class DispatchEventsHandler(INotifications notifications)
{
    /// <summary>
    /// The events handled in one transaction. An event with many recipients is one row for each, so a large one is
    /// spread over several transactions.
    /// </summary>
    public const int BatchSize = 200;

    /// <summary>Runs until no event waits, and returns how many were handled.</summary>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        int handled;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            handled = await notifications.DispatchAsync(BatchSize, cancellationToken);
            total += handled;
        }
        while (handled == BatchSize);

        return total;
    }
}
