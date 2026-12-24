using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>
/// Validates sign-up destinations and sends their codes over the matching channel: email for an address, WhatsApp
/// for a phone number. Start and resend share it, so both treat a method the same way.
/// </summary>
public sealed class RegistrationCodeDelivery(
    IVerificationCodeSender emails,
    PhoneCodeDelivery phones,
    IPhoneNumberParser phoneNumbers)
{
    /// <summary>Returns the destination for a typed email address, or null when it is unusable.</summary>
    public static CodeDestination? ForEmail(string? input) =>
        EmailDestination.TryCreate(input) is { } email ? new CodeDestination.ToEmail(email) : null;

    /// <summary>Returns the destination for a typed phone number, or null unless it is an international mobile number.</summary>
    public CodeDestination? ForPhone(string? input) =>
        phoneNumbers.TryParse(input) is { } phone ? new CodeDestination.ToPhone(phone) : null;

    /// <summary>Restores the destination stored in a draft. A stored value was validated when the draft was created.</summary>
    /// <exception cref="InvalidOperationException">The stored value no longer validates.</exception>
    public CodeDestination FromDraft(RegistrationMethod method, string stored) => (method switch
    {
        RegistrationMethod.Email => ForEmail(stored),
        RegistrationMethod.Phone => ForPhone(stored),
        _ => null
    }) ?? throw new InvalidOperationException("A stored draft holds an unusable destination.");

    /// <summary>
    /// Returns true once the provider accepts the code. WhatsApp sends also stop at the owner's daily budget, which
    /// reads as false like any other delivery failure.
    /// </summary>
    public Task<bool> SendAsync(CodeDestination destination, string code, CancellationToken cancellationToken) =>
        destination switch
        {
            CodeDestination.ToEmail email =>
                emails.SendRegistrationCodeAsync(email.Address, code, OneTimeCode.Lifetime, cancellationToken),
            CodeDestination.ToPhone phone => phones.SendAsync(phone.Value, code, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(destination))
        };
}
