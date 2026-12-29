using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Communities.Posts;

namespace WeCan.Api.Features.Communities;

/// <summary>A post of a community.</summary>
/// <param name="PostId">Its identifier.</param>
/// <param name="CommunityId">The community.</param>
/// <param name="Author">Who wrote it. Null after it was deleted.</param>
/// <param name="Text">What it says. Null after it was deleted, while replies to it are left.</param>
/// <param name="WrittenAt">When it was written, in UTC.</param>
/// <param name="Replies">How many replies the caller can read.</param>
/// <param name="CanDelete">Whether the caller may delete it.</param>
/// <param name="AuthorRole">
/// The role the author has now: owner, admin, moderator or member. Null after it was deleted, and when they are no member
/// any more.
/// </param>
public sealed record CommunityPostResponse(Guid PostId, Guid CommunityId, GroupPersonResponse? Author, string? Text,
    DateTimeOffset WrittenAt, int Replies, bool CanDelete, string? AuthorRole)
{
    /// <summary>Maps the application's post to the contract.</summary>
    internal static CommunityPostResponse From(CommunityPost post) => new(post.Id, post.CommunityId,
        post.Author is { } author ? GroupPersonResponse.From(author) : null, post.Text, post.WrittenAt, post.Replies,
        post.MayDelete, post.AuthorRoleCode);
}
