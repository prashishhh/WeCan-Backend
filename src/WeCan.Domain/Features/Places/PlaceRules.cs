namespace WeCan.Domain.Features.Places;

/// <summary>Limits, times and codes of places.</summary>
public static class PlaceRules
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 120;

    /// <summary>The longest address.</summary>
    public const int AddressMaxLength = 200;

    /// <summary>The longest text of the opening hours.</summary>
    public const int OpeningHoursMaxLength = 255;

    /// <summary>Digits after the point of a position, which is about one metre.</summary>
    public const int PositionDigits = 5;

    /// <summary>The source is read again when the last good reading is this old.</summary>
    /// <remarks>An hour less than a week, so the weekday stays the same whenever the check runs.</remarks>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromDays(7) - TimeSpan.FromHours(1);

    /// <summary>The pause after a reading that failed.</summary>
    public static readonly TimeSpan RefreshAgain = TimeSpan.FromHours(12);

    /// <summary>What a place can offer, by stable code.</summary>
    public static IReadOnlyList<string> Facilities { get; } = ["outdoor_seating", "toilets", "wheelchair", "wifi"];

    /// <summary>Whether a position can be one at all. The database knows whether it lies in Nepal.</summary>
    public static bool IsPosition(decimal latitude, decimal longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;

    /// <summary>The stable code of a source.</summary>
    public static string Code(PlaceSource source) => source switch
    {
        PlaceSource.OpenStreetMap => "openstreetmap",
        PlaceSource.Team => "wecan",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown place source.")
    };

    /// <summary>The stable code of a state.</summary>
    public static string Code(PlaceState state) => state switch
    {
        PlaceState.Draft => "draft",
        PlaceState.Listed => "listed",
        PlaceState.NeedsChecking => "needs_checking",
        PlaceState.Hidden => "hidden",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown place state.")
    };

    /// <summary>The state with exactly this code, or null for any other text.</summary>
    public static PlaceState? State(string? code) => code switch
    {
        "draft" => PlaceState.Draft,
        "listed" => PlaceState.Listed,
        "needs_checking" => PlaceState.NeedsChecking,
        "hidden" => PlaceState.Hidden,
        _ => null
    };
}
