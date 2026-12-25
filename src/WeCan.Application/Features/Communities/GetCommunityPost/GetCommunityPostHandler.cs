using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.GetCommunityPost;

/// <summary>Opens one post, for example from a notification.</summary>
public sealed class GetCommunityPostHandler(FeatureGate gate, ICommunityPosts posts)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="postId">The post.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<Outcome<CommunityPost>> HandleAsync(Guid postId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<CommunityPost>.Refused(refusal)
            : await posts.GetAsync(entry.UserId, postId, cancellationToken);
    }
}
