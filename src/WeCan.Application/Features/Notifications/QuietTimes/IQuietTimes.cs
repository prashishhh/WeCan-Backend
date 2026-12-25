using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.QuietTimes;

/// <summary>The quiet hours that each person chose for their phones.</summary>
public interface IQuietTimes
{
    /// <summary>What the person chose, or null when the account may not use Discovery.</summary>
    Task<QuietTime?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves what the person chose. Alerts that quiet hours hold back are looked at again at once. Returns null when it
    /// was done.
    /// </summary>
    Task<Refusal?> SaveAsync(Guid userId, QuietTime quiet, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Quiet hours, and whether they count.</summary>
/// <param name="IsOn">False until the person switches them on.</param>
/// <param name="Hours">The hours. They are kept while they are off.</param>
public sealed record QuietTime(bool IsOn, QuietHours Hours)
{
    /// <summary>When the hours begin, as text.</summary>
    public string FromText => QuietHours.Text(Hours.From);

    /// <summary>When the hours end, as text.</summary>
    public string UntilText => QuietHours.Text(Hours.Until);

    /// <summary>The time zone of both, by its name.</summary>
    public string TimeZone => Hours.TimeZone;

    /// <summary>What a person sees who chose nothing yet.</summary>
    public static QuietTime Off { get; } = new(false, QuietHours.Suggested);
}
