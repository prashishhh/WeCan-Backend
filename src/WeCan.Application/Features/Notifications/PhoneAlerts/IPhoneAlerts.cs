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
public sealed record PhoneAlert(Guid NotificationId, Guid InstallationId, string RegistrationId,
    AlertLanguage Language, NotificationKind Kind, Guid SubjectId, DateTimeOffset At, int Attempts,
    AlertSettings Settings, bool IsWanted);

/// <summary>What became of an alert.</summary>
/// <param name="Alert">The alert.</param>
/// <param name="Fate">Whether it is over.</param>
/// <param name="NextAt">When to try again, for <see cref="AlertFate.TryAgain"/> only.</param>
public sealed record SettledAlert(PhoneAlert Alert, AlertFate Fate, DateTimeOffset? NextAt = null);

/// <summary>Whether an alert is over.</summary>
public enum AlertFate
{
    /// <summary>It was sent, or it is no longer worth sending.</summary>
    Over,

    /// <summary>It is sent again later.</summary>
    TryAgain,

    /// <summary>The app is no longer on that phone, so the phone is forgotten with everything that waits for it.</summary>
    PhoneGone
}
