using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Communities.BrowseCommunities;

/// <summary>One page of communities.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record CommunityListResponse(IReadOnlyList<CommunityCardResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static CommunityListResponse From(Page<CommunityCard> page) =>
        new([.. page.Items.Select(CommunityCardResponse.From)], page.Next?.Encode());
}
