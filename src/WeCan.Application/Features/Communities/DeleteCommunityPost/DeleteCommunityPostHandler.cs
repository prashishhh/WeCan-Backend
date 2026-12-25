using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.DeleteCommunityPost;

/// <summary>Deletes the text of a post.</summary>
public sealed class DeleteCommunityPostHandler(FeatureGate gate, ICommunityPosts posts, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="postId">The post.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid postId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal
            ?? await posts.DeleteAsync(entry.UserId, postId, clock.GetUtcNow(), cancellationToken);
    }
}
