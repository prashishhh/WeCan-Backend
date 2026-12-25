using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Connections.Connections;

/// <summary>Expires unanswered requests and empties the ones that closed some time ago.</summary>
public sealed class ConnectionCleanup(IConnections connections, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "connections";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        connections.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
