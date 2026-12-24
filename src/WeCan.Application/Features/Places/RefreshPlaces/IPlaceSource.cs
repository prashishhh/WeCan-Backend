namespace WeCan.Application.Features.Places.RefreshPlaces;

/// <summary>Where the entries come from. Another source can take its place without a change elsewhere (decision C19).</summary>
public interface IPlaceSource
{
    /// <summary>
    /// Reads every place of Nepal the source has. It throws when the reading is not complete, so half a list never counts
    /// as the whole one.
    /// </summary>
    Task<IReadOnlyList<SourcePlace>> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>What the source says about one place, cleaned and within the limits of <c>PlaceRules</c>.</summary>
/// <param name="ExternalId">The entry at the source, such as node/1.</param>
/// <param name="Name">Its name.</param>
/// <param name="CategoryCode">What it is.</param>
/// <param name="Address">Its address, or null when the source has none.</param>
/// <param name="Latitude">Its position.</param>
/// <param name="Longitude">Its position.</param>
/// <param name="OpeningHours">Its opening hours, or null.</param>
/// <param name="Facilities">What it offers, by code.</param>
public sealed record SourcePlace(string ExternalId, string Name, string CategoryCode, string? Address, decimal Latitude,
    decimal Longitude, string? OpeningHours, IReadOnlyList<string> Facilities);
