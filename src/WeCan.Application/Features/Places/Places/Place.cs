using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Places;

namespace WeCan.Application.Features.Places.Places;

/// <summary>What a list shows about a place.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Name">Its name.</param>
/// <param name="Category">What it is.</param>
/// <param name="Address">Its address, or null when the source has none and only the area is known.</param>
/// <param name="Area">The city or municipality it lies in.</param>
/// <param name="Source">Where the entry comes from.</param>
public sealed record PlaceCard(Guid Id, string Name, Choice Category, string? Address, AreaChoice Area,
    PlaceSource Source)
{
    /// <summary>The stable code of <see cref="Source"/>.</summary>
    public string SourceCode => PlaceRules.Code(Source);
}

/// <summary>Everything a place page shows.</summary>
/// <param name="Card">What a list shows.</param>
/// <param name="Latitude">Its position, for directions in the phone's own map app.</param>
/// <param name="Longitude">Its position.</param>
/// <param name="OpeningHours">As the source writes them, or null when nobody said.</param>
/// <param name="Facilities">What the source says it offers. A missing one is unknown, not absent.</param>
/// <param name="ExternalId">The entry at the source, such as node/1, or null for one the team added.</param>
/// <param name="CheckedAt">When it was last compared with the source or looked at by the team.</param>
public sealed record PlaceDetails(PlaceCard Card, decimal Latitude, decimal Longitude, string? OpeningHours,
    IReadOnlyList<string> Facilities, string? ExternalId, DateTimeOffset CheckedAt);
