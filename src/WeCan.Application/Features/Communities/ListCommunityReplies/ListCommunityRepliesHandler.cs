using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.ListCommunityReplies;

/// <summary>Lists the replies to a post, the oldest first.</summary>
public sealed class ListCommunityRepliesHandler(FeatureGate gate, ICommunityPosts posts)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="postId">The post.</param>
    /// <param name="cursor">The cursor of the page before.</param>
    /// <param name="limit">The wanted page size.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<Outcome<Page<CommunityReply>>> HandleAsync(Guid postId, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<CommunityReply>>.Refused(refusal);
        }

        return PageRequest.TryCreate(cursor, limit) is { } page
            ? await posts.ListRepliesAsync(entry.UserId, postId, page, cancellationToken)
            : new Outcome<Page<CommunityReply>>.Refused(new Refusal.Invalid());
    }
}
