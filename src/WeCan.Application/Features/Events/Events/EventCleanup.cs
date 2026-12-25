using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Events.Events;

/// <summary>Removes what is left of events that closed some time ago. Finished ones stay (decision C33).</summary>
public sealed class EventCleanup(IEvents events, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "events";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        events.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
