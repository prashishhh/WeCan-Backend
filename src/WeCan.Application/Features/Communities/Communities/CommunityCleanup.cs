using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>Closes communities that stayed without an owner (decision C26) and removes old drafts and requests.</summary>
public sealed class CommunityCleanup(ICommunities communities, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "communities";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        communities.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
