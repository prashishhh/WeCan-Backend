namespace WeCan.Domain.Features.Registration;

/// <summary>Limits on verification codes sent to one destination, counted across starts and resends.</summary>
public static class SendQuota
{
    public const int HourlyLimit = 5;
    public const int DailyLimit = 10;
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    public static readonly TimeSpan Day = TimeSpan.FromHours(24);

    /// <summary>
    /// Returns null when another code may be sent now. Otherwise returns how long to wait.
    /// </summary>
    /// <param name="previousSends">Times of earlier sends to the same destination within the last day.</param>
    public static TimeSpan? RetryAfter(IReadOnlyCollection<DateTimeOffset> previousSends, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(previousSends);
        var recent = previousSends.Where(sent => sent > now - Day && sent <= now).Order().ToArray();
        TimeSpan? wait = null;

        if (recent.Length > 0 && recent[^1] + Cooldown > now)
        {
            wait = Max(wait, recent[^1] + Cooldown - now);
        }

        var lastHour = recent.Where(sent => sent > now - Hour).ToArray();
        if (lastHour.Length >= HourlyLimit)
        {
            wait = Max(wait, lastHour[^HourlyLimit] + Hour - now);
        }

        if (recent.Length >= DailyLimit)
        {
            wait = Max(wait, recent[^DailyLimit] + Day - now);
        }

        return wait;
    }

    private static TimeSpan Max(TimeSpan? current, TimeSpan candidate) =>
        current is { } value && value > candidate ? value : candidate;
}
