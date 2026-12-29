using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Communities.ListCommunityReplies;

/// <summary>One page of replies.</summary>
/// <param name="Items">The oldest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record CommunityReplyListResponse(IReadOnlyList<CommunityReplyResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static CommunityReplyListResponse From(Page<CommunityReply> page) => new(
        [.. page.Items.Select(item => new CommunityReplyResponse(item.Id,
            item.Author is { } author ? GroupPersonResponse.From(author) : null, item.Text, item.WrittenAt,
            item.MayDelete, item.AuthorRoleCode))],
        page.Next?.Encode());
}

/// <summary>One reply.</summary>
/// <param name="ReplyId">Its identifier.</param>
/// <param name="Author">Who wrote it. Null after it was deleted.</param>
/// <param name="Text">What it says. Null after it was deleted.</param>
/// <param name="WrittenAt">When it was written, in UTC.</param>
/// <param name="CanDelete">Whether the caller may delete it.</param>
/// <param name="AuthorRole">
/// The role the author has now: owner, admin, moderator or member. Null after it was deleted, and when they are no member
/// any more.
/// </param>
public sealed record CommunityReplyResponse(Guid ReplyId, GroupPersonResponse? Author, string? Text,
    DateTimeOffset WrittenAt, bool CanDelete, string? AuthorRole);
