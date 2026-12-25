using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.DeleteCommunityReply;

/// <summary>Deletes the text of a reply.</summary>
public sealed class DeleteCommunityReplyHandler(FeatureGate gate, ICommunityPosts posts, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="replyId">The reply.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid replyId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal
            ?? await posts.DeleteReplyAsync(entry.UserId, replyId, clock.GetUtcNow(), cancellationToken);
    }
}
