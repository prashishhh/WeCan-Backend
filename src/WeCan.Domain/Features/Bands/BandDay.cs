using System.Globalization;

namespace WeCan.Domain.Features.Bands;

/// <summary>A day on the calendar of a person, which is not the same time everywhere.</summary>
/// <param name="From">When it begins, in UTC.</param>
/// <param name="Until">When the next one begins, in UTC.</param>
public sealed record BandDay(DateTimeOffset From, DateTimeOffset Until)
{
    /// <summary>Reads a date such as 2026-12-28, or returns null.</summary>
    /// <param name="text">The date in ISO 8601.</param>
    public static DateOnly? ParseDate(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && date.Year is >= 2000 and < 2100 ? date : null;

    /// <summary>The day in a time zone. On the nights when a clock is changed it has 23 or 25 hours.</summary>
    /// <param name="date">The date.</param>
    /// <param name="zone">The time zone.</param>
    public static BandDay Of(DateOnly date, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return new BandDay(Start(date, zone), Start(date.AddDays(1), zone));
    }

    private static DateTimeOffset Start(DateOnly date, TimeZoneInfo zone)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(midnight))
        {
            // Some clocks jump over midnight, and the day then begins where they land.
            midnight = midnight.AddMinutes(1);
        }

        // Where midnight comes twice, the day begins with the first one, which has the larger offset.
        var offset = zone.IsAmbiguousTime(midnight) ? zone.GetAmbiguousTimeOffsets(midnight).Max()
            : zone.GetUtcOffset(midnight);
        return new DateTimeOffset(midnight, offset).ToUniversalTime();
    }
}
