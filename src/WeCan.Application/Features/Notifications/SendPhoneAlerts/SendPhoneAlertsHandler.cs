using System.Collections.Concurrent;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.SendPhoneAlerts;

/// <summary>Sends every alert that is due.</summary>
/// <remarks>
/// Settings, blocks and sign-ins are looked at when an alert is sent and not when it was made. A server that stops
/// between sending and saving sends once more, and the phone replaces the first alert with the second.
///
/// In quiet hours an alert is held back, unless it would be useless afterwards. When they end, each phone gets one alert
/// for everything that is still unread, however much came.
/// </remarks>
public sealed class SendPhoneAlertsHandler(IPhoneAlerts alerts, IPhoneAlertSender sender, TimeProvider clock)
{
    /// <summary>The alerts taken at once.</summary>
    public const int BatchSize = 50;

    /// <summary>The push service takes one alert for each request, so a few run side by side.</summary>
    private const int AtOnce = 10;

    /// <summary>How long a batch belongs to this server. It is longer than the slowest batch can take.</summary>
    private static readonly TimeSpan Turn = TimeSpan.FromMinutes(3);

    /// <summary>Runs until no alert is due, and returns how many were sent.</summary>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var sent = 0;
        int taken;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var now = clock.GetUtcNow();
            var batch = await alerts.TakeAsync(BatchSize, now, now + Turn, cancellationToken);
            var settled = new ConcurrentBag<SettledAlert>();
            await Parallel.ForEachAsync(batch,
                new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = cancellationToken },
                async (alert, token) =>
                {
                    if (!IsStillDue(alert, now))
                    {
                        settled.Add(new SettledAlert(alert, AlertFate.Over));
                        return;
                    }

                    if (!AlertRules.ComesThrough(alert.Kind, alert.PlanStartsAt, now)
                        && alert.Quiet?.EndAfter(now) is { } end)
                    {
                        settled.Add(new SettledAlert(alert, AlertFate.Held, end));
                        return;
                    }

                    var delivery = await sender.SendAsync(Message(alert), token);
                    if (delivery.Outcome == AlertOutcome.Sent)
                    {
                        Interlocked.Increment(ref sent);
                    }

                    settled.Add(Settle(alert, delivery, clock.GetUtcNow()));
                });
            await alerts.SettleAsync(settled, cancellationToken);
            taken = batch.Count;
        }
        while (taken == BatchSize);

        return sent + await SendAfterQuietHoursAsync(cancellationToken);
    }

    private async Task<int> SendAfterQuietHoursAsync(CancellationToken cancellationToken)
    {
        var sent = 0;
        int taken;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var now = clock.GetUtcNow();
            var batch = await alerts.TakeHeldAsync(BatchSize, now, now + Turn, cancellationToken);
            var settled = new ConcurrentBag<SettledHeldAlerts>();
            await Parallel.ForEachAsync(batch,
                new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = cancellationToken },
                async (phone, token) =>
                {
                    // The person may have moved the end of the hours, or travelled.
                    if (phone.Quiet?.EndAfter(now) is { } end)
                    {
                        settled.Add(new SettledHeldAlerts(phone, AlertFate.Held, end));
                        return;
                    }

                    var groups = phone.Kinds.Select(AlertRules.Group).OfType<AlertGroup>()
                        .Where(phone.Settings.Allows).Order().ToArray();
                    if (groups.Length == 0)
                    {
                        settled.Add(new SettledHeldAlerts(phone, AlertFate.Over));
                        return;
                    }

                    // The Android app has a channel for each group. One the person did not switch off carries it.
                    var delivery = await sender.SendAsync(new AlertMessage(phone.RegistrationId,
                        AlertTexts.Summary(phone.Language), AlertRules.Code(groups[0]), AlertRules.SummaryCode,
                        SubjectId: null, NotificationId: null, now + AlertRules.SummaryDeliveredWithin), token);
                    if (delivery.Outcome == AlertOutcome.Sent)
                    {
                        Interlocked.Increment(ref sent);
                    }

                    settled.Add(Settle(phone, delivery, clock.GetUtcNow()));
                });
            await alerts.SettleHeldAsync(settled, cancellationToken);
            taken = batch.Count;
        }
        while (taken == BatchSize);

        return sent;
    }

    private static SettledHeldAlerts Settle(HeldAlerts phone, AlertDelivery delivery, DateTimeOffset now) =>
        delivery.Outcome switch
        {
            AlertOutcome.PhoneGone => new SettledHeldAlerts(phone, AlertFate.PhoneGone),
            AlertOutcome.Unavailable when phone.Attempts < AlertRules.SummaryAttempts => new SettledHeldAlerts(phone,
                AlertFate.TryAgain, now + AlertRules.Pause(phone.Attempts, delivery.RetryAfter)),
            _ => new SettledHeldAlerts(phone, AlertFate.Over)
        };

    private static bool IsStillDue(PhoneAlert alert, DateTimeOffset now) =>
        alert.IsWanted && now - alert.At < AlertRules.TriedFor
        && AlertRules.Group(alert.Kind) is { } group && alert.Settings.Allows(group);

    private static AlertMessage Message(PhoneAlert alert) =>
        new(alert.RegistrationId, AlertTexts.For(alert.Kind, alert.Language),
            AlertRules.Code(AlertRules.Group(alert.Kind)!.Value), NotificationRules.Code(alert.Kind), alert.SubjectId,
            alert.NotificationId, alert.At + AlertRules.DeliveredWithin(alert.Kind));

    private static SettledAlert Settle(PhoneAlert alert, AlertDelivery delivery, DateTimeOffset now)
    {
        switch (delivery.Outcome)
        {
            case AlertOutcome.PhoneGone:
                return new SettledAlert(alert, AlertFate.PhoneGone);
            case AlertOutcome.Unavailable:
                var next = now + AlertRules.Pause(alert.Attempts, delivery.RetryAfter);
                return next - alert.At < AlertRules.TriedFor
                    ? new SettledAlert(alert, AlertFate.TryAgain, next)
                    : new SettledAlert(alert, AlertFate.Over);
            default:
                return new SettledAlert(alert, AlertFate.Over);
        }
    }
}
