using PhoneNumbers;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>
/// Validates phone numbers with libphonenumber, the open-source port of Google's numbering plan data, and reduces them
/// to E.164.
/// </summary>
/// <remarks>
/// Input is screened before parsing: only a leading plus sign, ASCII digits, spaces, dashes, dots and brackets are
/// accepted, up to <see cref="MaxInputLength"/> characters. The library's own leniency, such as letters on a keypad,
/// other digit scripts and extension markers, is therefore never reached. Only numbers that can be mobile are
/// accepted, because WhatsApp cannot reach a landline.
/// </remarks>
internal sealed class LibPhoneNumberParser : IPhoneNumberParser
{
    /// <summary>The longest input considered, separators included.</summary>
    internal const int MaxInputLength = 32;

    private static readonly PhoneNumberUtil Numbers = PhoneNumberUtil.GetInstance();

    public PhoneDestination? TryParse(string? input)
    {
        if (input is null)
        {
            return null;
        }

        var trimmed = input.Trim();
        if (trimmed.Length is < 2 or > MaxInputLength || trimmed[0] != '+' || !IsScreened(trimmed.AsSpan(1)))
        {
            return null;
        }

        PhoneNumber number;
        try
        {
            // No default region: a number without its country code is refused rather than guessed.
            number = Numbers.Parse(trimmed, null);
        }
        catch (NumberParseException)
        {
            return null;
        }

        if (number.HasExtension || !Numbers.IsValidNumber(number)
            || Numbers.GetNumberType(number) is not (PhoneNumberType.MOBILE or PhoneNumberType.FIXED_LINE_OR_MOBILE))
        {
            return null;
        }

        return PhoneDestination.TryCreate(Numbers.Format(number, PhoneNumberFormat.E164), number.CountryCode);
    }

    private static bool IsScreened(ReadOnlySpan<char> rest)
    {
        foreach (var character in rest)
        {
            if (!char.IsAsciiDigit(character) && character is not (' ' or '-' or '.' or '(' or ')'))
            {
                return false;
            }
        }

        return true;
    }
}
