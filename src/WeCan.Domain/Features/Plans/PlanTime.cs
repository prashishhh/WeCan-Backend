namespace WeCan.Domain.Features.Plans;

/// <summary>When a plan with a date takes place. Activities use it, and Events will.</summary>
public sealed record PlanTime
{
    /// <summary>How far ahead a plan may start (decision C33).</summary>
    public static readonly TimeSpan FarthestStart = TimeSpan.FromDays(90);

    private const int TimeZoneMaxLength = 64;

    private PlanTime(DateTimeOffset startsAt, DateTimeOffset endsAt, string timeZone)
    {
        StartsAt = startsAt;
        EndsAt = endsAt;
        TimeZone = timeZone;
    }

    /// <summary>The start, in UTC.</summary>
    public DateTimeOffset StartsAt { get; }

    /// <summary>The end, in UTC.</summary>
    public DateTimeOffset EndsAt { get; }

    /// <summary>The time zone the plan is shown in, by its name in the IANA list, such as Asia/Kathmandu.</summary>
    public string TimeZone { get; }

    /// <summary>
    /// Checks what a person entered. Returns null when the start is not in the future or too far ahead, the end is not
    /// after the start or too long after it, or the time zone is unknown.
    /// </summary>
    /// <param name="startsAt">The start.</param>
    /// <param name="endsAt">The end.</param>
    /// <param name="timeZone">The name of the time zone.</param>
    /// <param name="longest">The longest time between start and end.</param>
    /// <param name="now">The present moment.</param>
    public static PlanTime? TryCreate(DateTimeOffset startsAt, DateTimeOffset endsAt, string? timeZone,
        TimeSpan longest, DateTimeOffset now) =>
        startsAt > now && startsAt - now <= FarthestStart && endsAt > startsAt && endsAt - startsAt <= longest
            && IsKnown(timeZone)
            ? new PlanTime(startsAt.ToUniversalTime(), endsAt.ToUniversalTime(), timeZone!)
            : null;

    /// <summary>
    /// When the people who take part are reminded: a day before, or two hours before when a day is over already. Null
    /// when the plan starts sooner than that.
    /// </summary>
    public static DateTimeOffset? ReminderAt(DateTimeOffset startsAt, DateTimeOffset now) =>
        startsAt - now > TimeSpan.FromDays(1) ? startsAt - TimeSpan.FromDays(1)
        : startsAt - now > TimeSpan.FromHours(2) ? startsAt - TimeSpan.FromHours(2)
        : null;

    private static bool IsKnown(string? timeZone) =>
        timeZone is { Length: > 0 and <= TimeZoneMaxLength } && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var found)
            && found.HasIanaId && found.Id == timeZone;
}
