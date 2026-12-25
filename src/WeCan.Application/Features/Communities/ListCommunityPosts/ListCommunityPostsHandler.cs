using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.ListCommunityPosts;

/// <summary>Lists the posts of a community, the newest first.</summary>
public sealed class ListCommunityPostsHandler(FeatureGate gate, ICommunityPosts posts)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="cursor">The cursor of the page before.</param>
    /// <param name="limit">The wanted page size.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<Outcome<Page<CommunityPost>>> HandleAsync(Guid communityId, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<CommunityPost>>.Refused(refusal);
        }

        return PageRequest.TryCreate(cursor, limit) is { } page
            ? await posts.ListAsync(entry.UserId, communityId, page, cancellationToken)
            : new Outcome<Page<CommunityPost>>.Refused(new Refusal.Invalid());
    }
}
