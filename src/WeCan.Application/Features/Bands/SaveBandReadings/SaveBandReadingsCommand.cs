namespace WeCan.Application.Features.Bands.SaveBandReadings;

/// <summary>Readings as the app sent them.</summary>
/// <param name="ConnectionId">The pairing they belong to.</param>
/// <param name="Steps">Slots of steps, or null for none.</param>
/// <param name="HeartRates">Heart rates, or null for none.</param>
public sealed record SaveBandReadingsCommand(Guid? ConnectionId, IReadOnlyList<SentSteps?>? Steps,
    IReadOnlyList<SentHeartRate?>? HeartRates);

/// <summary>One slot of steps.</summary>
/// <param name="StartsAt">When it began, with an offset.</param>
/// <param name="Steps">The steps.</param>
/// <param name="DistanceMeters">The distance, when known.</param>
/// <param name="Calories">Kilocalories, when known.</param>
public sealed record SentSteps(string? StartsAt, int? Steps, int? DistanceMeters, int? Calories);

/// <summary>One heart rate.</summary>
/// <param name="MeasuredAt">When it was measured, with an offset.</param>
/// <param name="BeatsPerMinute">The heart rate.</param>
public sealed record SentHeartRate(string? MeasuredAt, int? BeatsPerMinute);
