using WeCan.Application.Features.Registration.Delivery;

namespace WeCan.Application.Features.Login.PasswordReset;

/// <summary>A reset code waiting to be delivered to an account's own contact.</summary>
/// <param name="Channel">Email or WhatsApp.</param>
/// <param name="Address">The contact as stored on the account: an email address or an E.164 phone number.</param>
/// <param name="Code">The six-digit code. Held only in memory until it is sent.</param>
public sealed record PasswordResetCode(DeliveryChannel Channel, string Address, string Code)
{
    /// <summary>Keeps the address and the code out of any log line that formats the message.</summary>
    public override string ToString() => nameof(PasswordResetCode);
}
