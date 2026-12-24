using Microsoft.Extensions.Logging;
using WeCan.Application.Features.Registration.Delivery;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>
/// Reports budget usage as log entries with fixed event ids, so the hosting provider's log alerts can notify the
/// owner. A warning marks 50% and 80%; an error marks 100%, after which paid sends stop until the window ends.
/// </summary>
internal sealed partial class LoggedMessageBudgetAlerts(ILogger<LoggedMessageBudgetAlerts> logger) : IMessageBudgetAlerts
{
    /// <summary>The event id of a partial-usage alert.</summary>
    internal const int PartlyUsedEventId = 4101;

    /// <summary>The event id of the alert that the budget is used up.</summary>
    internal const int UsedUpEventId = 4102;

    public void BudgetReached(int percentage, int dailyLimit)
    {
        if (percentage >= 100)
        {
            LogUsedUp(logger, dailyLimit);
        }
        else
        {
            LogPartlyUsed(logger, percentage, dailyLimit);
        }
    }

    [LoggerMessage(EventId = PartlyUsedEventId, Level = LogLevel.Warning,
        Message = "The daily WhatsApp message budget is {Percentage}% used (cap {DailyLimit}).")]
    private static partial void LogPartlyUsed(ILogger logger, int percentage, int dailyLimit);

    [LoggerMessage(EventId = UsedUpEventId, Level = LogLevel.Error,
        Message = "The daily WhatsApp message budget of {DailyLimit} is used up. WhatsApp codes stop until the window ends.")]
    private static partial void LogUsedUp(ILogger logger, int dailyLimit);
}
