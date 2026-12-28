namespace WeCan.Domain.Features.Notifications;

/// <summary>Which notifications also reach the phone, for how long, and how often sending is tried.</summary>
public static class AlertRules
{
    /// <summary>The most phones an account is reached on. A sixth sign-in ends another one, so more are left over.</summary>
    public const int MostPhones = 10;

    /// <summary>The longest accepted registration of a phone at the push service.</summary>
    public const int LongestRegistration = 512;

    /// <summary>
    /// A phone that did not report for this long is forgotten. The app reports at every start, and the push service
    /// itself takes a phone for lost after a month.
    /// </summary>
    public static readonly TimeSpan PhoneKeptFor = TimeSpan.FromDays(60);

    /// <summary>How long sending is tried. An alert that comes later than this helps nobody.</summary>
    public static readonly TimeSpan TriedFor = TimeSpan.FromHours(1);

    /// <summary>The first pause after a failure, as the push service asks for. Each further one is twice as long.</summary>
    private static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(1);

    /// <summary>The group of a kind, or null for one that stays in the app.</summary>
    public static AlertGroup? Group(NotificationKind kind) => kind switch
    {
        NotificationKind.MessageReceived => AlertGroup.Messages,
        NotificationKind.ConnectionRequested or NotificationKind.ActivityRequested
            or NotificationKind.CommunityRequested or NotificationKind.ApplicationReceived => AlertGroup.Requests,
        NotificationKind.NowInvitationReceived or NotificationKind.ActivityInvited
            or NotificationKind.CommunityInvited => AlertGroup.Invitations,
        NotificationKind.ConnectionAccepted or NotificationKind.ConnectionMatched
            or NotificationKind.NowInvitationAccepted
            or NotificationKind.ActivityAccepted or NotificationKind.ActivityDeclined
            or NotificationKind.CommunityAccepted or NotificationKind.ApplicationAccepted
            or NotificationKind.ApplicationDeclined => AlertGroup.Answers,
        NotificationKind.ActivityChanged or NotificationKind.ActivityCancelled or NotificationKind.EventChanged
            or NotificationKind.EventCancelled or NotificationKind.EventRegistrationRemoved
            or NotificationKind.NowPlanCancelled => AlertGroup.Changes,
        NotificationKind.ActivityReminder or NotificationKind.EventReminder => AlertGroup.Reminders,
        _ => null
    };

    /// <summary>The stable code of a group. The Android app names its notification channels after them.</summary>
    public static string Code(AlertGroup group) => group switch
    {
        AlertGroup.Messages => "messages",
        AlertGroup.Requests => "requests",
        AlertGroup.Invitations => "invitations",
        AlertGroup.Answers => "answers",
        AlertGroup.Changes => "changes",
        AlertGroup.Reminders => "reminders",
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Unknown alert group.")
    };

    /// <summary>
    /// How long the push service keeps an alert for a phone that is switched off. What is about the next hours is
    /// dropped sooner.
    /// </summary>
    public static TimeSpan DeliveredWithin(NotificationKind kind) => kind switch
    {
        NotificationKind.NowInvitationReceived or NotificationKind.NowInvitationAccepted
            or NotificationKind.NowPlanCancelled or NotificationKind.ActivityReminder or NotificationKind.EventReminder => TimeSpan.FromHours(1),
        _ => TimeSpan.FromDays(1)
    };

    /// <summary>How soon a plan starts whose changes and reminder come through quiet hours.</summary>
    public static readonly TimeSpan SoonPlan = TimeSpan.FromHours(12);

    /// <summary>How long the push service keeps the one alert after quiet hours.</summary>
    public static readonly TimeSpan SummaryDeliveredWithin = TimeSpan.FromHours(12);

    /// <summary>How often the one alert after quiet hours is tried. The pauses add up to about an hour.</summary>
    public const int SummaryAttempts = 6;

    /// <summary>The code of the one alert after quiet hours. It is about no single record.</summary>
    public const string SummaryCode = "notifications_waiting";

    /// <summary>
    /// Whether an alert reaches the phone in quiet hours too, because it would be useless afterwards: somebody accepted
    /// to meet now or cannot come after all, or a plan that starts soon was changed, cancelled or is about to begin.
    /// </summary>
    /// <param name="kind">What happened.</param>
    /// <param name="planStartsAt">When the plan starts that it is about, or null.</param>
    /// <param name="now">The present moment.</param>
    public static bool ComesThrough(NotificationKind kind, DateTimeOffset? planStartsAt, DateTimeOffset now) =>
        kind is NotificationKind.NowInvitationAccepted or NotificationKind.NowPlanCancelled
        || (Group(kind) is AlertGroup.Changes or AlertGroup.Reminders && planStartsAt - now <= SoonPlan);

    /// <summary>How long to wait after a failed attempt.</summary>
    /// <param name="attempts">How many attempts were made, the failed one included.</param>
    /// <param name="asked">What the push service asked for, or null when it did not say.</param>
    public static TimeSpan Pause(int attempts, TimeSpan? asked)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        var pause = FirstPause * Math.Pow(2, Math.Min(attempts, 7) - 1);
        return asked > pause ? asked.Value : pause;
    }
}
