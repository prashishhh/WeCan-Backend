using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.PasswordReset;

/// <summary>
/// Delivers one queued reset code: by email for an email account, or over WhatsApp, within the owner's daily message
/// budget, for a phone account.
/// </summary>
/// <remarks>
/// Each code gets a single attempt. A failed send is reported to the caller and never retried, so a slow provider
/// can never deliver two messages; the person can ask for a new code after the one-minute wait.
/// </remarks>
public sealed class SendPasswordResetCodeHandler(
    IPasswordResetEmailSender emails,
    PhoneCodeDelivery phones,
    IPhoneNumberParser phoneNumbers)
{
    /// <summary>Returns true once the provider accepts the code.</summary>
    /// <exception cref="InvalidOperationException">A stored phone number no longer validates.</exception>
    public Task<bool> HandleAsync(PasswordResetCode message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Channel switch
        {
            DeliveryChannel.Email => emails.SendPasswordResetCodeAsync(message.Address, message.Code,
                PasswordResetRules.CodeLifetime, cancellationToken),
            DeliveryChannel.WhatsApp => phones.SendAsync(phoneNumbers.TryParse(message.Address)
                ?? throw new InvalidOperationException("An account holds an unusable phone number."),
                message.Code, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(message))
        };
    }
}
