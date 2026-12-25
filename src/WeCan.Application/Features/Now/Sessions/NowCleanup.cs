using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Now.Sessions;

/// <summary>Removes the sessions that closed some time ago, with their invitations.</summary>
public sealed class NowCleanup(INowSessions sessions, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "now";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        sessions.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
