using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Moderation.ListStaffPlaces;

/// <summary>One page of places for the team.</summary>
/// <param name="Items">By name.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record StaffPlaceListResponse(IReadOnlyList<StaffPlaceCardResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static StaffPlaceListResponse From(Page<StaffPlaceCard> page) =>
        new([.. page.Items.Select(StaffPlaceCardResponse.From)], page.Next?.Encode());
}
