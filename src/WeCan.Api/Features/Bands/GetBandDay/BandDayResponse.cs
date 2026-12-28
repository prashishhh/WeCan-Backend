using WeCan.Application.Features.Bands.Readings;

namespace WeCan.Api.Features.Bands.GetBandDay;

/// <summary>What the band brought on one day.</summary>
/// <param name="Date">The day.</param>
/// <param name="TimeZone">The time zone the day was read in.</param>
/// <param name="Steps">The steps.</param>
/// <param name="HeartRate">The heart rate, or null when none was measured.</param>
public sealed record BandDayResponse(string Date, string TimeZone, BandDayStepsResponse Steps,
    BandDayHeartRateResponse? HeartRate)
{
    internal static BandDayResponse Of(string date, string timeZone, DayReadings day) => new(date, timeZone,
        new BandDayStepsResponse(day.Steps.Sum(slot => slot.Steps), day.Steps.Sum(slot => slot.DistanceMeters ?? 0),
            day.Steps.Sum(slot => slot.Calories ?? 0),
            [.. day.Steps.Select(slot =>
                new BandStepSlotResponse(slot.StartsAt, slot.Steps, slot.DistanceMeters, slot.Calories))]),
        day.HeartRates.Count == 0
            ? null
            : new BandDayHeartRateResponse(day.HeartRates.Min(item => item.BeatsPerMinute),
                day.HeartRates.Max(item => item.BeatsPerMinute),
                (int)Math.Round(day.HeartRates.Average(item => item.BeatsPerMinute), MidpointRounding.AwayFromZero),
                [.. day.HeartRates.Select(item => new BandHeartRateResponse(item.MeasuredAt, item.BeatsPerMinute))]));
}

/// <summary>The steps of a day.</summary>
/// <param name="Total">All steps.</param>
/// <param name="DistanceMeters">The distance of the slots that have one.</param>
/// <param name="Calories">The kilocalories of the slots that have them.</param>
/// <param name="Slots">Every quarter of an hour with steps, oldest first.</param>
public sealed record BandDayStepsResponse(int Total, int DistanceMeters, int Calories,
    IReadOnlyList<BandStepSlotResponse> Slots);

/// <summary>A quarter of an hour.</summary>
/// <param name="StartsAt">When it began, in UTC.</param>
/// <param name="Steps">The steps.</param>
/// <param name="DistanceMeters">The distance, or null.</param>
/// <param name="Calories">Kilocalories, or null.</param>
public sealed record BandStepSlotResponse(DateTimeOffset StartsAt, int Steps, int? DistanceMeters, int? Calories);

/// <summary>The heart rate of a day.</summary>
/// <param name="Lowest">The lowest reading.</param>
/// <param name="Highest">The highest reading.</param>
/// <param name="Average">The average of the readings, rounded.</param>
/// <param name="Readings">Every reading, oldest first.</param>
public sealed record BandDayHeartRateResponse(int Lowest, int Highest, int Average,
    IReadOnlyList<BandHeartRateResponse> Readings);

/// <summary>One heart rate.</summary>
/// <param name="MeasuredAt">The minute, in UTC.</param>
/// <param name="BeatsPerMinute">The heart rate.</param>
public sealed record BandHeartRateResponse(DateTimeOffset MeasuredAt, int BeatsPerMinute);
