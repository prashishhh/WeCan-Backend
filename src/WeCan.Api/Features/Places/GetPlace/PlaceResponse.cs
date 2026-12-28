using WeCan.Application.Features.Places.Places;

namespace WeCan.Api.Features.Places.GetPlace;

/// <summary>Everything a place page shows.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Latitude">Its position, for directions in the phone's own map app.</param>
/// <param name="Longitude">Its position.</param>
/// <param name="OpeningHours">In the notation of OpenStreetMap, such as Mo-Fr 09:00-17:00. Null when unknown.</param>
/// <param name="Facilities">outdoor_seating, toilets, wheelchair and wifi. A missing one is unknown, not absent.</param>
/// <param name="CheckedAt">When it was last compared with its source or looked at by the team, in UTC.</param>
/// <param name="SourceUrl">The entry at OpenStreetMap, or null for a place the team added.</param>
/// <param name="Credit">What the app shows beside it, or null for a place the team added.</param>
/// <param name="CoverCredit">What the app shows with the photo of the place, or null when it needs no credit.</param>
/// <param name="Saved">Whether the caller saved it.</param>
public sealed record PlaceResponse(PlaceCardResponse Card, decimal Latitude, decimal Longitude, string? OpeningHours,
    IReadOnlyList<string> Facilities, DateTimeOffset CheckedAt, string? SourceUrl, PlaceCreditResponse? Credit,
    CoverCreditResponse? CoverCredit, bool Saved)
{
    /// <summary>Maps the application's place to the contract.</summary>
    internal static PlaceResponse From(PlaceDetails details) => new(PlaceCardResponse.From(details.Card),
        details.Latitude, details.Longitude, details.OpeningHours, details.Facilities, details.CheckedAt,
        details.ExternalId is { } entry ? $"https://www.openstreetmap.org/{entry}" : null,
        details.ExternalId is null ? null : PlaceCreditResponse.OpenStreetMap,
        details.CoverCredit is { } credit ? new CoverCreditResponse(credit.Text, credit.Url) : null, details.IsSaved);
}

/// <summary>The credit of a photo, which its licence or its owner asks for.</summary>
/// <param name="Text">The text to show, such as who took it and the licence.</param>
/// <param name="Url">The page that the text links to.</param>
public sealed record CoverCreditResponse(string Text, string Url);
