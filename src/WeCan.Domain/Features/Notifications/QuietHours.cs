using System.Globalization;

namespace WeCan.Domain.Features.Notifications;

/// <summary>The hours of the day in which a person's phones stay silent (decision C45).</summary>
/// <param name="From">When they begin, on the clock of the time zone.</param>
/// <param name="Until">When they end. An earlier time than <paramref name="From"/> is on the next day.</param>
/// <param name="TimeZone">The time zone, by its name in the IANA list.</param>
public sealed record QuietHours(TimeOnly From, TimeOnly Until, string TimeZone)
{
    private const string Format = "HH:mm";

    /// <summary>What the app suggests before a person chose anything.</summary>
    public static QuietHours Suggested { get; } = new(new TimeOnly(22, 0), new TimeOnly(7, 0), "Asia/Kathmandu");

    /// <summary>Reads a time such as 22:00, or returns null.</summary>
    public static TimeOnly? ParseTime(string? text) =>
        TimeOnly.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time : null;

    /// <summary>Writes a time such as 22:00.</summary>
    public static string Text(TimeOnly time) => time.ToString(Format, CultureInfo.InvariantCulture);

    /// <summary>When the quiet hours that are running now end, in UTC, or null when none are.</summary>
    /// <remarks>
    /// The times follow the clock on the wall, also on the nights when it is changed. A time zone that this server does
    /// not know silences nothing, because a missed alert is worse than a loud one.
    /// </remarks>
    public DateTimeOffset? EndAfter(DateTimeOffset now)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(TimeZone, out var zone))
        {
            return null;
        }

        var wall = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var time = TimeOnly.FromDateTime(wall);
        if (!time.IsBetween(From, Until))
        {
            return null;
        }

        var day = DateOnly.FromDateTime(wall);
        var end = (time < Until ? day : day.AddDays(1)).ToDateTime(Until);
        while (zone.IsInvalidTime(end))
        {
            // The clock jumps over this time tonight, so the hours end where it lands.
            end = end.AddMinutes(1);
        }

        var ended = new DateTimeOffset(end, zone.GetUtcOffset(end)).ToUniversalTime();
        return ended > now ? ended : now.AddMinutes(1);
    }
}
