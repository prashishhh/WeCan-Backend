namespace WeCan.Domain.Features.Registration;

/// <summary>
/// A mobile number accepted for verification over WhatsApp, held in E.164 form such as <c>+9779812345678</c>.
/// </summary>
/// <remarks>
/// Every spelling of a number, with or without spaces, dashes or brackets, reduces to the same E.164 value, so one
/// number can never be stored or counted twice. Deciding whether a number is a real mobile number needs numbering
/// plan data and happens before this type is created; this type checks only the canonical shape.
/// </remarks>
public sealed class PhoneDestination
{
    /// <summary>The most digits an E.164 number may have, country code included.</summary>
    public const int MaxDigits = 15;

    private const int MinNationalDigits = 4;

    private PhoneDestination(string number, int countryCode)
    {
        Number = number;
        CountryCode = countryCode;
    }

    /// <summary>The E.164 number used for delivery, uniqueness and storage.</summary>
    public string Number { get; }

    /// <summary>The country calling code, such as 977 for Nepal.</summary>
    public int CountryCode { get; }

    /// <summary>The value shared by every spelling of the number. Used for limits and lookups.</summary>
    public string LookupKey => Number;

    /// <summary>
    /// Keeps the country code and the last two digits, for example <c>+977 ******78</c>. The number of hidden digits
    /// is fixed, so the mask does not reveal the length of the number.
    /// </summary>
    public string Masked => $"+{CountryCode} ******{Number[^2..]}";

    /// <summary>
    /// Accepts a number already reduced to E.164 together with its country calling code. Returns null when the two
    /// disagree or the shape is not E.164, without saying why.
    /// </summary>
    /// <param name="e164">The number in E.164 form: a plus sign followed by up to 15 digits, the first not zero.</param>
    /// <param name="countryCode">The country calling code the number starts with, from 1 to 999.</param>
    public static PhoneDestination? TryCreate(string? e164, int countryCode)
    {
        if (e164 is null || countryCode is < 1 or > 999 || e164.Length is < 2 or > MaxDigits + 1 || e164[0] != '+'
            || e164[1] == '0' || e164.AsSpan(1).ContainsAnyExceptInRange('0', '9'))
        {
            return null;
        }

        var prefix = countryCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!e164.AsSpan(1).StartsWith(prefix, StringComparison.Ordinal)
            || e164.Length - 1 - prefix.Length < MinNationalDigits)
        {
            return null;
        }

        return new PhoneDestination(e164, countryCode);
    }
}
