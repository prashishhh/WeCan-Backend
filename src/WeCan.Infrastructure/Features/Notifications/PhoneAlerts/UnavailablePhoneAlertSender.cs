using WeCan.Application.Features.Notifications.PhoneAlerts;

namespace WeCan.Infrastructure.Features.Notifications.PhoneAlerts;

/// <summary>Stands in while no push service is configured. Everything stays in the list inside the app.</summary>
internal sealed class UnavailablePhoneAlertSender : IPhoneAlertSender
{
    public bool IsAvailable => false;

    public Task<AlertDelivery> SendAsync(AlertMessage message, CancellationToken cancellationToken) =>
        Task.FromResult(new AlertDelivery(AlertOutcome.Unavailable));
}
