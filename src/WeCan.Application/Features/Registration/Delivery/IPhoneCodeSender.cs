namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>Delivers verification codes to phone numbers over WhatsApp. There is no SMS fallback.</summary>
/// <remarks>Callers go through <see cref="PhoneCodeDelivery"/>, which applies the daily message budget first.</remarks>
public interface IPhoneCodeSender
{
    /// <summary>
    /// Returns true once the provider accepts the message for delivery. Makes a single attempt and never logs the
    /// number or the code.
    /// </summary>
    /// <param name="phoneNumber">The destination in E.164 form.</param>
    /// <param name="code">The six-digit code.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    Task<bool> SendVerificationCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken);
}
