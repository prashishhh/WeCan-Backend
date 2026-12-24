using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>Turns a phone number typed by a person into its one canonical E.164 form.</summary>
public interface IPhoneNumberParser
{
    /// <summary>
    /// Returns the number when it is a valid mobile number written in international form, starting with a plus sign
    /// and the country code. Spaces, dashes, dots and brackets are ignored. Returns null for anything else, including
    /// landlines, numbers with extensions and numbers without a country code, without saying why.
    /// </summary>
    PhoneDestination? TryParse(string? input);
}
