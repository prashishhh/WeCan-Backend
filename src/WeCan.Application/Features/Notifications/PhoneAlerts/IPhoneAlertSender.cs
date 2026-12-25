using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.PhoneAlerts;

/// <summary>Hands alerts to the push service, which brings them to the phones.</summary>
public interface IPhoneAlertSender
{
    /// <summary>Whether a push service is configured. While it is not, no alert is prepared.</summary>
    bool IsAvailable { get; }

    /// <summary>Hands over one alert in a single attempt. A failure is an answer and no exception.</summary>
    Task<AlertDelivery> SendAsync(AlertMessage message, CancellationToken cancellationToken);
}

/// <summary>What the push service gets to know. It holds no name and nothing that a person wrote.</summary>
/// <param name="RegistrationId">The phone.</param>
/// <param name="Text">What the phone shows.</param>
/// <param name="Group">The group, as the Android app names its channels.</param>
/// <param name="Type">The code of the kind, for the app.</param>
/// <param name="SubjectId">The record the app opens, or null for the list of notifications.</param>
/// <param name="NotificationId">The notification the app marks as read, or null when it is about several.</param>
/// <param name="ExpiresAt">When the push service gives up on a phone it cannot reach.</param>
public sealed record AlertMessage(string RegistrationId, AlertText Text, string Group, string Type, Guid? SubjectId,
    Guid? NotificationId, DateTimeOffset ExpiresAt);

/// <summary>What the push service answered.</summary>
/// <param name="Outcome">Whether it took the alert.</param>
/// <param name="RetryAfter">How long it asked to wait, or null when it did not say.</param>
public sealed record AlertDelivery(AlertOutcome Outcome, TimeSpan? RetryAfter = null);

/// <summary>Whether the push service took an alert.</summary>
public enum AlertOutcome
{
    /// <summary>It took it.</summary>
    Sent,

    /// <summary>It does not know the phone any more.</summary>
    PhoneGone,

    /// <summary>It is busy or cannot be reached.</summary>
    Unavailable,

    /// <summary>It will never take this alert.</summary>
    Refused
}
