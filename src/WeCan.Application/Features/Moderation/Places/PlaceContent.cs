using WeCan.Domain.Features.Places;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Moderation.Places;

/// <summary>What the team wants a place to say, as the dashboard sent it.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Category">The code of its category.</param>
/// <param name="Address">Its address, or null when only the area is known.</param>
/// <param name="Latitude">Its position.</param>
/// <param name="Longitude">Its position.</param>
/// <param name="OpeningHours">Its opening hours, or null when nobody knows them.</param>
/// <param name="Facilities">What it offers, by code.</param>
public sealed record PlaceInput(string? Name, string? Category, string? Address, decimal Latitude, decimal Longitude,
    string? OpeningHours, IReadOnlyList<string>? Facilities);

/// <summary>The checked and cleaned form of <see cref="PlaceInput"/>. The database knows the categories and the area.</summary>
public sealed record PlaceContent
{
    private PlaceContent() { }

    /// <summary>Its name, on one line.</summary>
    public required string Name { get; init; }

    /// <summary>The code of its category.</summary>
    public required string Category { get; init; }

    /// <summary>Its address, on one line, or null.</summary>
    public string? Address { get; init; }

    /// <summary>Its position, to about one metre.</summary>
    public decimal Latitude { get; init; }

    /// <summary>Its position, to about one metre.</summary>
    public decimal Longitude { get; init; }

    /// <summary>Its opening hours, on one line, or null.</summary>
    public string? OpeningHours { get; init; }

    /// <summary>What it offers, in one order and without repeats.</summary>
    public required IReadOnlyList<string> Facilities { get; init; }

    /// <summary>Returns the content, or null with the name of the first wrong field.</summary>
    internal static (PlaceContent? Content, string Field) TryCreate(PlaceInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Line(input.Name, PlaceRules.NameMaxLength) is not { } name)
        {
            return (null, "name");
        }

        if (input.Category is not { } category || !DiscoveryProfileRules.IsChoiceCode(category))
        {
            return (null, "category");
        }

        if (!TryLine(input.Address, PlaceRules.AddressMaxLength, out var address))
        {
            return (null, "address");
        }

        if (!PlaceRules.IsPosition(input.Latitude, input.Longitude))
        {
            return (null, "position");
        }

        if (!TryLine(input.OpeningHours, PlaceRules.OpeningHoursMaxLength, out var hours))
        {
            return (null, "openingHours");
        }

        string[] facilities = [.. (input.Facilities ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return facilities.All(PlaceRules.Facilities.Contains)
            ? (new PlaceContent
            {
                Name = name,
                Category = category,
                Address = address,
                Latitude = Round(input.Latitude),
                Longitude = Round(input.Longitude),
                OpeningHours = hours,
                Facilities = facilities
            }, "")
            : (null, "facilities");
    }

    private static string? Line(string? text, int maxLength) =>
        PlainText.TryClean(text, maxLength) is { } clean && !clean.Contains('\n', StringComparison.Ordinal)
            ? clean : null;

    private static bool TryLine(string? text, int maxLength, out string? line)
    {
        line = Line(text, maxLength);
        return line is not null || string.IsNullOrWhiteSpace(text);
    }

    private static decimal Round(decimal degrees) =>
        Math.Round(degrees, PlaceRules.PositionDigits, MidpointRounding.AwayFromZero);
}
