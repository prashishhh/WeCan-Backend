using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Communities.ListCommunityPosts;

/// <summary>One page of posts.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record CommunityPostListResponse(IReadOnlyList<CommunityPostResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static CommunityPostListResponse From(Page<CommunityPost> page) =>
        new([.. page.Items.Select(CommunityPostResponse.From)], page.Next?.Encode());
}
