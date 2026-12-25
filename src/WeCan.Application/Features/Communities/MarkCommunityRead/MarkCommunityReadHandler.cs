using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.MarkCommunityRead;

/// <summary>Remembers up to which post the caller has read a community.</summary>
public sealed class MarkCommunityReadHandler(FeatureGate gate, ICommunityPosts posts)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="postId">The newest post the caller has seen.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid communityId, Guid postId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal
            ?? await posts.MarkReadAsync(entry.UserId, communityId, postId, cancellationToken);
    }
}
