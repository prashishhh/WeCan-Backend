namespace WeCan.Api.Features.Bands.SaveBandReadings;

/// <summary>What became of the readings.</summary>
/// <param name="Saved">How many are kept, also those that were there already.</param>
/// <param name="Ignored">How many were left out. Sending them again changes nothing.</param>
/// <param name="LastSavedAt">When readings last arrived, or null.</param>
public sealed record SaveBandReadingsResponse(int Saved, int Ignored, DateTimeOffset? LastSavedAt);
