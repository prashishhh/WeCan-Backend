using WeCan.Application.Features.Places.Places;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Places.BrowsePlaces;

/// <summary>One page of places.</summary>
/// <param name="Items">By name.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
/// <param name="Credit">What the app shows beside the list, as the licence of the data asks.</param>
public sealed record PlaceListResponse(IReadOnlyList<PlaceCardResponse> Items, string? NextCursor,
    PlaceCreditResponse Credit)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static PlaceListResponse From(Page<PlaceCard> page) => new(
        [.. page.Items.Select(PlaceCardResponse.From)], page.Next?.Encode(), PlaceCreditResponse.OpenStreetMap);
}
