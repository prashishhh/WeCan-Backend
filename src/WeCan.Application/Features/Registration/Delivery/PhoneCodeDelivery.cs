using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>
/// Sends a verification code over WhatsApp within the owner's daily budget. Every phone flow sends through this
/// class, so no flow can go around the cap.
/// </summary>
/// <remarks>
/// The budget is counted in the database and shared by every API server. A message is counted before it is sent,
/// so a failed or slow send still uses budget and the cap is never exceeded, even under concurrent requests. Alerts
/// are raised by the message that reaches each threshold, so each fires once per window.
/// </remarks>
public sealed class PhoneCodeDelivery(
    IPhoneCodeSender sender,
    ISharedRateLimits limits,
    IMessageBudgetAlerts alerts,
    PhoneDeliverySettings settings)
{
    /// <summary>The name of the shared limit that holds the daily count.</summary>
    public const string BudgetName = "whatsapp-daily-budget";

    // The budget is one count for the whole service, not per person.
    private const string Everyone = "all";

    /// <summary>
    /// Returns true once the provider accepts the message. Returns false when WhatsApp is not configured, the daily
    /// budget is used up or the provider fails. The caller treats every false the same way and offers another
    /// sign-up method.
    /// </summary>
    /// <param name="phone">The verified-shape destination.</param>
    /// <param name="code">The six-digit code.</param>
    /// <param name="cancellationToken">Cancels counting and sending.</param>
    public async Task<bool> SendAsync(PhoneDestination phone, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(phone);
        if (!settings.Enabled)
        {
            return false;
        }

        var usage = await limits.AcquireAsync(new SharedLimit(BudgetName, settings.DailyMessageLimit,
            MessageBudget.Window), Everyone, cancellationToken);
        if (MessageBudget.AlertReachedBy(usage.Count, settings.DailyMessageLimit) is { } percentage)
        {
            alerts.BudgetReached(percentage, settings.DailyMessageLimit);
        }

        if (usage.RetryAfter is not null)
        {
            return false;
        }

        return await sender.SendVerificationCodeAsync(phone.Number, code, cancellationToken);
    }
}
