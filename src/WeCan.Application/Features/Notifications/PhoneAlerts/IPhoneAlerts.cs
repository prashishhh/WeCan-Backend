using WeCan.Application.Features.Notifications.Phones;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.PhoneAlerts;

/// <summary>The alerts that wait to be sent, one for each notification and phone.</summary>
/// <remarks>
/// They are added in the transaction that adds the notification and disappear with it, so an alert is neither lost nor
/// sent for something that was read or taken back meanwhile.
/// </remarks>
public interface IPhoneAlerts
{
    /// <summary>
    /// Takes the alerts that are due, the longest waiting first. Nobody else gets them before <paramref name="until"/>,
    /// and they come again after it when the server stopped before it settled them.
    /// </summary>
    Task<IReadOnlyList<PhoneAlert>> TakeAsync(int most, DateTimeOffset now, DateTimeOffset until,
        CancellationToken cancellationToken);

    /// <summary>Saves what became of alerts that were taken.</summary>
    Task SettleAsync(IReadOnlyCollection<SettledAlert> alerts, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the phones whose quiet hours are over, each once with everything that was held back for it. The same turn
    /// as for <see cref="TakeAsync"/> applies.
    /// </summary>
    Task<IReadOnlyList<HeldAlerts>> TakeHeldAsync(int most, DateTimeOffset now, DateTimeOffset until,
        CancellationToken cancellationToken);

    /// <summary>Saves what became of phones that were taken.</summary>
    Task SettleHeldAsync(IReadOnlyCollection<SettledHeldAlerts> phones, CancellationToken cancellationToken);
}

/// <summary>One alert for one phone, as it stands when it is taken.</summary>
/// <param name="NotificationId">The notification it is about.</param>
/// <param name="InstallationId">The phone.</param>
/// <param name="RegistrationId">What the push service calls the phone.</param>
/// <param name="Language">The language of the phone.</param>
/// <param name="Kind">What happened.</param>
/// <param name="SubjectId">The record it is about.</param>
/// <param name="At">When it happened.</param>
/// <param name="Attempts">How often it was taken, this time included.</param>
/// <param name="Settings">What the person switched on.</param>
/// <param name="IsWanted">
/// Whether it still concerns the person: unread, on a phone that is signed in, with an account that may use Discovery,
/// and not about somebody they no longer deal with.
/// </param>
/// <param name="Quiet">The quiet hours of the person, or null when they have none.</param>
/// <param name="PlanStartsAt">When the plan starts that a change or reminder is about, or null.</param>
public sealed record PhoneAlert(Guid NotificationId, Guid InstallationId, string RegistrationId,
    AlertLanguage Language, NotificationKind Kind, Guid SubjectId, DateTimeOffset At, int Attempts,
    AlertSettings Settings, bool IsWanted, QuietHours? Quiet = null, DateTimeOffset? PlanStartsAt = null);

/// <summary>What became of an alert.</summary>
/// <param name="Alert">The alert.</param>
/// <param name="Fate">Whether it is over.</param>
/// <param name="NextAt">When to try again, or when the quiet hours end that hold it back.</param>
public sealed record SettledAlert(PhoneAlert Alert, AlertFate Fate, DateTimeOffset? NextAt = null);

/// <summary>Whether an alert is over.</summary>
public enum AlertFate
{
    /// <summary>It was sent, or it is no longer worth sending.</summary>
    Over,

    /// <summary>It is sent again later.</summary>
    TryAgain,

    /// <summary>The app is no longer on that phone, so the phone is forgotten with everything that waits for it.</summary>
    PhoneGone,

    /// <summary>It came in quiet hours. It counts for the one alert after them and is not sent itself.</summary>
    Held
}

/// <summary>What was held back for one phone, as it stands when its quiet hours are over.</summary>
/// <param name="UserId">Whose phone it is.</param>
/// <param name="InstallationId">The phone.</param>
/// <param name="RegistrationId">What the push service calls the phone.</param>
/// <param name="Language">The language of the phone.</param>
/// <param name="Settings">What the person switched on.</param>
/// <param name="Quiet">The quiet hours of the person now, or null when they have none any more.</param>
/// <param name="Kinds">The kinds that still concern the person, by the rule of <see cref="PhoneAlert.IsWanted"/>.</param>
/// <param name="Attempts">How often the phone was tried, this time included.</param>
public sealed record HeldAlerts(Guid UserId, Guid InstallationId, string RegistrationId, AlertLanguage Language,
    AlertSettings Settings, QuietHours? Quiet, IReadOnlyList<NotificationKind> Kinds, int Attempts);

/// <summary>What became of a phone after its quiet hours.</summary>
/// <param name="Phone">The phone.</param>
/// <param name="Fate">Whether it is over.</param>
/// <param name="NextAt">When to try again, or when the new quiet hours end.</param>
public sealed record SettledHeldAlerts(HeldAlerts Phone, AlertFate Fate, DateTimeOffset? NextAt = null);
