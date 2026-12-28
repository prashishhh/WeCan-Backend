using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Now.ListNowInvitations;

/// <summary>One page of invitations in one direction.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record NowInvitationListResponse(IReadOnlyList<NowInvitationResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static NowInvitationListResponse From(Page<NowInvitation> page) =>
        new([.. page.Items.Select(NowInvitationResponse.From)], page.Next?.Encode());
}
