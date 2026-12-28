namespace WeCan.Application.Features.Bands.GetBandDay;

/// <summary>The day to show, as the app sent it.</summary>
/// <param name="Date">The date, such as 2026-12-28.</param>
/// <param name="TimeZone">The time zone of the phone, by its name in the IANA list.</param>
public sealed record GetBandDayQuery(string? Date, string? TimeZone);
