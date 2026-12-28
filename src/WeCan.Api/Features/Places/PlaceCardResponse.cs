using WeCan.Api.Features.Media;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Places.Places;

namespace WeCan.Api.Features.Places;

/// <summary>What a list shows about a place.</summary>
/// <param name="PlaceId">Its identifier.</param>
/// <param name="Name">Its name, as the source writes it, in English or Nepali.</param>
/// <param name="Category">What it is.</param>
/// <param name="Address">Its address, or null when only the area is known.</param>
/// <param name="Area">The city or municipality it lies in.</param>
/// <param name="Source">openstreetmap, or wecan for one the team added.</param>
/// <param name="Cover">Where to open the photo of the place, or null without one.</param>
public sealed record PlaceCardResponse(Guid PlaceId, string Name, ChoiceResponse Category, string? Address,
    AreaResponse Area, string Source, PhotoLinksResponse? Cover)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static PlaceCardResponse From(PlaceCard card) => new(card.Id, card.Name,
        new ChoiceResponse(card.Category.Code, card.Category.Name, card.Category.NameNe), card.Address,
        AreaResponse.From(card.Area), card.SourceCode,
        card.Cover is { } cover ? PhotoLinksResponse.From(cover) : null);
}
