namespace WeCan.Application.Features.Notifications.MarkNotificationRead;

/// <summary>The outcome of marking a notification as read. Contains no HTTP types.</summary>
public abstract record MarkNotificationReadResult
{
    private MarkNotificationReadResult() { }

    /// <summary>It is read, now or already.</summary>
    public sealed record Marked : MarkNotificationReadResult;

    /// <summary>The caller has no such notification.</summary>
    public sealed record NotFound : MarkNotificationReadResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : MarkNotificationReadResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : MarkNotificationReadResult;
}
