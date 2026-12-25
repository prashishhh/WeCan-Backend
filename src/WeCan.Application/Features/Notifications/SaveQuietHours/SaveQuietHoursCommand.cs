namespace WeCan.Application.Features.Notifications.SaveQuietHours;

/// <summary>Quiet hours as the app sent them.</summary>
/// <param name="IsOn">Whether they count.</param>
/// <param name="From">When they begin, such as 22:00.</param>
/// <param name="Until">When they end, such as 07:00.</param>
/// <param name="TimeZone">The time zone of the phone, by its name in the IANA list.</param>
public sealed record SaveQuietHoursCommand(bool? IsOn, string? From, string? Until, string? TimeZone);
