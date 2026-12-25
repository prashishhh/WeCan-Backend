namespace WeCan.Application.Features.Moderation.StaffAlerts;

/// <summary>
/// Tells the team about new urgent report cases, and managers about cases that nobody looked at in time (decision C43).
/// </summary>
public sealed class AlertStaffHandler(IStaffAlerts alerts, IStaffAlertEmailSender emails, TimeProvider clock)
{
    /// <summary>Runs once and returns how many emails were sent.</summary>
    public Task<int> HandleAsync(CancellationToken cancellationToken) =>
        alerts.DeliverAsync(clock.GetUtcNow(), emails.SendStaffAlertAsync, cancellationToken);
}
