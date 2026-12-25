using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.NotificationList;

/// <summary>Removes old notifications.</summary>
public sealed class NotificationCleanup(INotifications notifications, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "notifications";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        notifications.RemoveOlderAsync(clock.GetUtcNow() - NotificationRules.KeptFor, cancellationToken);
}
