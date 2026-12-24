namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>Whether WhatsApp delivery is configured, and the owner's daily cap on paid messages.</summary>
/// <param name="Enabled">True only when a WhatsApp provider is configured.</param>
/// <param name="DailyMessageLimit">The most paid messages allowed in one budget window. At least 1 when enabled.</param>
public sealed record PhoneDeliverySettings(bool Enabled, int DailyMessageLimit)
{
    /// <summary>Settings for an environment without WhatsApp. Nothing is sent and nothing is counted.</summary>
    public static PhoneDeliverySettings Disabled { get; } = new(false, 0);
}
