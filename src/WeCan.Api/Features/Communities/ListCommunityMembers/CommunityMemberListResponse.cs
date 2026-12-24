using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Communities.ListCommunityMembers;

/// <summary>One page of the people of a community.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record CommunityMemberListResponse(IReadOnlyList<CommunityMemberResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static CommunityMemberListResponse From(Page<CommunityMember> page) => new(
        [.. page.Items.Select(item => new CommunityMemberResponse(GroupPersonResponse.From(item.Person), item.RoleCode,
            item.StateCode, item.Since))],
        page.Next?.Encode());
}

/// <summary>One person of a community.</summary>
/// <param name="Person">Who it is.</param>
/// <param name="Role">member, moderator, admin or owner.</param>
/// <param name="Status">accepted, pending, invited or banned.</param>
/// <param name="Since">When they joined, asked, were invited or were banned, in UTC.</param>
public sealed record CommunityMemberResponse(GroupPersonResponse Person, string Role, string Status,
    DateTimeOffset Since);
