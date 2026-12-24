namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>Tells the owner how much of the daily paid-message budget has been used.</summary>
public interface IMessageBudgetAlerts
{
    /// <summary>Raised once per window when usage reaches 50%, 80% or 100% of the cap.</summary>
    /// <param name="percentage">The percentage reached.</param>
    /// <param name="dailyLimit">The configured cap.</param>
    void BudgetReached(int percentage, int dailyLimit);
}
