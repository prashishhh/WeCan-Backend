using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.Phones;

/// <summary>Forgets phones on which the app was not opened for a long time.</summary>
public sealed class PhoneCleanup(IPhones phones, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "phones";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        phones.RemoveOlderAsync(clock.GetUtcNow() - AlertRules.PhoneKeptFor, cancellationToken);
}
