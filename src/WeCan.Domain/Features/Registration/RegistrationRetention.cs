namespace WeCan.Domain.Features.Registration;

/// <summary>
/// How long registration records are kept after they stop being useful, and how often they are removed.
/// </summary>
/// <remarks>
/// Every period is measured with the database clock. The grace period keeps a record a little longer than its own
/// deadline, so a small difference between server clocks can never remove a draft that a request still treats as live.
/// </remarks>
public static class RegistrationRetention
{
    /// <summary>How often the cleanup job runs.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    /// <summary>Extra time a record is kept after its deadline.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromHours(1);

    /// <summary>Send history must cover the longest quota window, so daily limits survive draft cleanup.</summary>
    public static readonly TimeSpan SendHistory = SendQuota.Day + Grace;

    /// <summary>Security events are kept for 180 days, then removed.</summary>
    public static readonly TimeSpan SecurityEvents = TimeSpan.FromDays(180);

    /// <summary>The most rows one statement removes, so a large backlog never holds long locks.</summary>
    public const int BatchSize = 1000;

    /// <summary>The most batches per table in one run. A larger backlog continues on the next run.</summary>
    public const int MaxBatchesPerRun = 100;
}
