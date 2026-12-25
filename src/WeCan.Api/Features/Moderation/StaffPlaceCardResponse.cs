using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Moderation.Places;

namespace WeCan.Api.Features.Moderation;

/// <summary>What the list of the team shows about a place.</summary>
/// <param name="PlaceId">Its identifier.</param>
/// <param name="Name">Its name.</param>
/// <param name="Category">The code of its category.</param>
/// <param name="Address">Its address, or null when only the area is known.</param>
/// <param name="Area">The city or municipality it lies in.</param>
/// <param name="Source">openstreetmap, or wecan for one the team added.</param>
/// <param name="Status">draft, listed, needs_checking for one that OpenStreetMap lost, or hidden.</param>
public sealed record StaffPlaceCardResponse(Guid PlaceId, string Name, string Category, string? Address,
    AreaResponse Area, string Source, string Status)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static StaffPlaceCardResponse From(StaffPlaceCard card) => new(card.Id, card.Name, card.CategoryCode,
        card.Address, AreaResponse.From(card.Area), card.SourceCode, card.StateCode);
}
