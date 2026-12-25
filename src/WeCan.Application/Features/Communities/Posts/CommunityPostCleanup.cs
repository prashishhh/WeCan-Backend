using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Communities.Posts;

/// <summary>Removes deleted posts that nobody replied to.</summary>
public sealed class CommunityPostCleanup(ICommunityPosts posts, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "community posts";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        posts.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
