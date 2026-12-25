using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.Phones;

/// <summary>The phones a person is reached on, and what they want to hear about there.</summary>
public interface IPhones
{
    /// <summary>What the person switched on, or null when the account may not use Discovery.</summary>
    Task<AlertSettings?> GetSettingsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Saves what the person switched on. Returns null when it was done.</summary>
    Task<Refusal?> SaveSettingsAsync(Guid userId, AlertSettings settings, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Adds a phone, or refreshes the one with this installation. A registration that belonged to another account or
    /// installation moves here. Beyond <see cref="AlertRules.MostPhones"/>, the ones not heard of for longest are
    /// forgotten. Returns null when it was done.
    /// </summary>
    Task<Refusal?> RegisterAsync(Guid userId, Phone phone, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Forgets a phone of the account. One that is not there changes nothing.</summary>
    Task RemoveAsync(Guid userId, Guid installationId, CancellationToken cancellationToken);

    /// <summary>Forgets every phone that did not report since the given time, and returns how many.</summary>
    Task<int> RemoveOlderAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

/// <summary>One installation of the app on a phone.</summary>
/// <param name="InstallationId">The identifier that the app made when it was installed.</param>
/// <param name="SessionId">The sign-in that registers it. Alerts stop when it ends.</param>
/// <param name="RegistrationId">What the push service calls this installation.</param>
/// <param name="Language">The language of its alerts.</param>
public sealed record Phone(Guid InstallationId, Guid SessionId, string RegistrationId, AlertLanguage Language);
