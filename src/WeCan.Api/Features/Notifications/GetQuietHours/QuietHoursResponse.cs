using WeCan.Application.Features.Notifications.QuietTimes;

namespace WeCan.Api.Features.Notifications.GetQuietHours;

/// <summary>When the caller's phones stay silent.</summary>
/// <param name="IsOn">False until the person switches the hours on.</param>
/// <param name="From">When they begin, such as 22:00.</param>
/// <param name="Until">When they end, such as 07:00. An earlier time than from is on the next day.</param>
/// <param name="TimeZone">The time zone both are read in, such as Asia/Kathmandu.</param>
public sealed record QuietHoursResponse(bool IsOn, string From, string Until, string TimeZone)
{
    internal static QuietHoursResponse Of(QuietTime quiet) =>
        new(quiet.IsOn, quiet.FromText, quiet.UntilText, quiet.TimeZone);
}
