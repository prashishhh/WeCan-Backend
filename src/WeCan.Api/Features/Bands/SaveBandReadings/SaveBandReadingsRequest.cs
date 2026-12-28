using System.Text.Json.Serialization;
using WeCan.Application.Features.Bands.SaveBandReadings;

namespace WeCan.Api.Features.Bands.SaveBandReadings;

/// <summary>What the app copied from the band.</summary>
/// <param name="ConnectionId">The pairing the readings belong to.</param>
/// <param name="Steps">Slots of steps, at most 2,500.</param>
/// <param name="HeartRates">Heart rates, at most 2,500.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveBandReadingsRequest(Guid? ConnectionId = null, IReadOnlyList<BandStepsRequest?>? Steps = null,
    IReadOnlyList<BandHeartRateRequest?>? HeartRates = null)
{
    internal SaveBandReadingsCommand Command() => new(ConnectionId,
        Steps?.Select(item => item is null
            ? null : new SentSteps(item.StartsAt, item.Steps, item.DistanceMeters, item.Calories)).ToArray(),
        HeartRates?.Select(item => item is null
            ? null : new SentHeartRate(item.MeasuredAt, item.BeatsPerMinute)).ToArray());
}

/// <summary>A quarter of an hour.</summary>
/// <param name="StartsAt">When it began, with an offset, such as 2026-12-28T06:15:00+05:45.</param>
/// <param name="Steps">The steps.</param>
/// <param name="DistanceMeters">The distance, when known.</param>
/// <param name="Calories">Kilocalories, when known.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BandStepsRequest(string? StartsAt = null, int? Steps = null, int? DistanceMeters = null,
    int? Calories = null);

/// <summary>One heart rate.</summary>
/// <param name="MeasuredAt">When it was measured, with an offset.</param>
/// <param name="BeatsPerMinute">The heart rate.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BandHeartRateRequest(string? MeasuredAt = null, int? BeatsPerMinute = null);
