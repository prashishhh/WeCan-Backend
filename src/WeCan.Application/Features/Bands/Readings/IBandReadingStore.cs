using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;

namespace WeCan.Application.Features.Bands.Readings;

/// <summary>The readings that bands brought. Only their owner ever sees them.</summary>
public interface IBandReadingStore
{
    /// <summary>
    /// Saves the readings of the connected band that can be true. Saving one again never counts it twice.
    /// </summary>
    Task<Outcome<SavedReadings>> SaveAsync(Guid userId, CopiedReadings readings, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>The readings of one day, oldest first, or null when the account may not use a band.</summary>
    Task<DayReadings?> ReadAsync(Guid userId, BandDay day, CancellationToken cancellationToken);
}

/// <summary>What the app copied from a band.</summary>
/// <param name="ConnectionId">The pairing they belong to.</param>
/// <param name="Steps">Slots of steps.</param>
/// <param name="HeartRates">Heart rates.</param>
public sealed record CopiedReadings(Guid ConnectionId, IReadOnlyList<StepSlot> Steps,
    IReadOnlyList<HeartRate> HeartRates);

/// <summary>What became of a copy.</summary>
/// <param name="Saved">How many readings are kept now, also those that were there already.</param>
/// <param name="Ignored">How many were left out, because they cannot be true or name the same time twice.</param>
/// <param name="LastSavedAt">When readings last arrived, or null when none ever did.</param>
public sealed record SavedReadings(int Saved, int Ignored, DateTimeOffset? LastSavedAt);

/// <summary>The readings of one day.</summary>
/// <param name="Steps">Slots of steps.</param>
/// <param name="HeartRates">Heart rates.</param>
public sealed record DayReadings(IReadOnlyList<SavedSteps> Steps, IReadOnlyList<SavedHeartRate> HeartRates);

/// <summary>A saved slot of steps.</summary>
/// <param name="StartsAt">When it began, in UTC.</param>
/// <param name="Steps">The steps.</param>
/// <param name="DistanceMeters">The distance, or null.</param>
/// <param name="Calories">Kilocalories, or null.</param>
public sealed record SavedSteps(DateTimeOffset StartsAt, int Steps, int? DistanceMeters, int? Calories);

/// <summary>A saved heart rate.</summary>
/// <param name="MeasuredAt">The minute, in UTC.</param>
/// <param name="BeatsPerMinute">The heart rate.</param>
public sealed record SavedHeartRate(DateTimeOffset MeasuredAt, int BeatsPerMinute);
