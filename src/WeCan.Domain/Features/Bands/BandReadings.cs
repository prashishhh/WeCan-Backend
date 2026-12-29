using System.Globalization;

namespace WeCan.Domain.Features.Bands;

/// <summary>What a person walked in a quarter of an hour.</summary>
/// <param name="StartsAt">When the quarter began, in UTC.</param>
/// <param name="Steps">The steps.</param>
/// <param name="DistanceMeters">The distance, or null when the band gave none.</param>
/// <param name="Calories">The energy in kilocalories, or null when the band gave none.</param>
public sealed record StepSlot(DateTimeOffset StartsAt, int Steps, int? DistanceMeters, int? Calories);

/// <summary>One heart rate.</summary>
/// <param name="MeasuredAt">The minute of the measurement, in UTC.</param>
/// <param name="BeatsPerMinute">The heart rate.</param>
public sealed record HeartRate(DateTimeOffset MeasuredAt, int BeatsPerMinute);

/// <summary>Which readings of a band are kept.</summary>
/// <remarks>
/// A band sometimes reports a value that cannot be true, such as a heart rate of 0 when it was not worn. Such a reading
/// is left out, and the others of the same copy are saved. Refusing the whole copy would lose them, because the band
/// overwrites its memory after a few days.
/// </remarks>
public static class BandReadings
{
    /// <summary>How long one slot of steps is. Every offset of the world is a multiple of it, also that of Nepal.</summary>
    public static readonly TimeSpan SlotLength = TimeSpan.FromMinutes(15);

    /// <summary>A phone without internet keeps readings for a while, so they may arrive late.</summary>
    public static readonly TimeSpan OldestAccepted = TimeSpan.FromDays(31);

    /// <summary>How far the clock of a phone may be ahead.</summary>
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(10);

    /// <summary>The most readings of one kind in a request. A week of steps is 672, and of heart rate 2,016.</summary>
    public const int MostInOneRequest = 2_500;

    private const int MostSteps = 5_000;
    private const int MostMeters = 15_000;
    private const int MostCalories = 1_000;
    private const int LowestHeartRate = 25;
    private const int HighestHeartRate = 250;

    /// <summary>
    /// Reads a time such as 2026-12-28T06:15:00+05:45, or returns null. The offset is required, because a time without
    /// one could mean any place.
    /// </summary>
    /// <param name="text">The time in ISO 8601, to the second.</param>
    public static DateTimeOffset? ParseTime(string? text) =>
        DateTimeOffset.TryParseExact(text, ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:sszzz"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
                ? time.ToUniversalTime() : null;

    /// <summary>
    /// The slots to keep, one for each quarter of an hour. When a copy names a quarter twice, the larger count is the
    /// later one, because a slot only grows.
    /// </summary>
    /// <param name="slots">The slots as they were sent.</param>
    /// <param name="connectedAt">When the band was connected. Nothing from before is kept.</param>
    /// <param name="now">The time of the request.</param>
    public static IReadOnlyList<StepSlot> Kept(IEnumerable<StepSlot> slots, DateTimeOffset connectedAt,
        DateTimeOffset now) =>
        [.. slots
            .Where(slot => slot.Steps is > 0 and <= MostSteps && slot.DistanceMeters is null or >= 0 and <= MostMeters
                && slot.Calories is null or >= 0 and <= MostCalories
                && slot.StartsAt.UtcTicks % SlotLength.Ticks == 0
                && IsInTime(slot.StartsAt, connectedAt - SlotLength, now))
            .GroupBy(slot => slot.StartsAt)
            .Select(same => same.MaxBy(slot => slot.Steps)!)];

    /// <summary>The heart rates to keep, at most one for each minute.</summary>
    /// <param name="readings">The heart rates as they were sent.</param>
    /// <param name="connectedAt">When the band was connected. Nothing from before is kept.</param>
    /// <param name="now">The time of the request.</param>
    public static IReadOnlyList<HeartRate> Kept(IEnumerable<HeartRate> readings, DateTimeOffset connectedAt,
        DateTimeOffset now) =>
        [.. readings
            .Where(reading => reading.BeatsPerMinute is >= LowestHeartRate and <= HighestHeartRate
                && IsInTime(reading.MeasuredAt, connectedAt, now))
            .GroupBy(reading => reading.MeasuredAt.AddTicks(-(reading.MeasuredAt.UtcTicks % TimeSpan.TicksPerMinute)))
            .Select(same => same.Last() with { MeasuredAt = same.Key })];

    private static bool IsInTime(DateTimeOffset time, DateTimeOffset after, DateTimeOffset now) =>
        time >= after && time >= now - OldestAccepted && time <= now + ClockTolerance;
}
