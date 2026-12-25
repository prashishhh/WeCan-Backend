namespace WeCan.Domain.Features.Plans;

/// <summary>The names of time zones that are accepted: those of the IANA list, such as Asia/Kathmandu.</summary>
public static class TimeZoneNames
{
    private const int MaxLength = 64;

    /// <summary>Whether the name is on the list, in exactly this spelling.</summary>
    public static bool IsKnown(string? timeZone) =>
        timeZone is { Length: > 0 and <= MaxLength } && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var found)
            && found.HasIanaId && found.Id == timeZone;
}
