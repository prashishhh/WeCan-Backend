using WeCan.Application.Outcomes;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Communities.Posts;

/// <summary>Posts and replies of communities.</summary>
/// <remarks>
/// A viewer who may not read them gets <see cref="Refusal.NotFound"/>, whatever the reason. After a block, neither of the
/// two people reads the other's texts. Every new text locks the community, so it and a closing or removal take turns.
/// </remarks>
public interface ICommunityPosts
{
    /// <summary>Writes a post as a member. The same client identifier gives the first post again.</summary>
    Task<Outcome<Guid>> CreateAsync(Guid userId, Guid communityId, Guid clientId, string text, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Replies to a post as a member and tells its author. Repeating it gives the first reply again.</summary>
    Task<Outcome<Guid>> ReplyAsync(Guid userId, Guid postId, Guid clientId, string text, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>One post that the viewer may read.</summary>
    Task<Outcome<CommunityPost>> GetAsync(Guid userId, Guid postId, CancellationToken cancellationToken);

    /// <summary>The community of each of these posts. A post in one that the viewer may not read is left out.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> FindCommunitiesAsync(Guid userId, IReadOnlyCollection<Guid> postIds,
        CancellationToken cancellationToken);

    /// <summary>The posts of a community, the newest first.</summary>
    Task<Outcome<Page<CommunityPost>>> ListAsync(Guid userId, Guid communityId, PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>The replies to a post, the oldest first.</summary>
    Task<Outcome<Page<CommunityReply>>> ListRepliesAsync(Guid userId, Guid postId, PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the text of a post, by its author at any time or by a moderator. Its replies stay. Repeating it changes
    /// nothing.
    /// </summary>
    Task<Refusal?> DeleteAsync(Guid userId, Guid postId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The same for a reply.</summary>
    Task<Refusal?> DeleteReplyAsync(Guid userId, Guid replyId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Remembers the newest post a member has seen. It never goes back.</summary>
    Task<Refusal?> MarkReadAsync(Guid userId, Guid communityId, Guid postId, CancellationToken cancellationToken);

    /// <summary>Removes deleted posts without any reply left, some time later. Returns their number.</summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
