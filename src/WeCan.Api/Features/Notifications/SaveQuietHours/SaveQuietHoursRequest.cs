using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Notifications.SaveQuietHours;

/// <summary>When the caller's phones stay silent. All four are required, also to switch the hours off.</summary>
/// <param name="IsOn">Whether the hours count.</param>
/// <param name="From">When they begin, as HH:mm.</param>
/// <param name="Until">When they end, as HH:mm. An earlier time than from is on the next day.</param>
/// <param name="TimeZone">The time zone of the phone, by its name in the IANA list.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveQuietHoursRequest(bool? IsOn = null, string? From = null, string? Until = null,
    string? TimeZone = null);
