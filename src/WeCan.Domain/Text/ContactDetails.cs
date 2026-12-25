using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WeCan.Domain.Text;

/// <summary>Finds phone numbers, email addresses and links in a text that strangers will read.</summary>
/// <remarks>
/// The check is a safeguard against ordinary writing, not proof that a determined person cannot hide a number in words;
/// reports and staff handle that.
/// </remarks>
public static partial class ContactDetails
{
    /// <summary>A phone number has at least this many digits when other characters separate them.</summary>
    private const int SeparatedPhoneDigits = 9;

    /// <summary>
    /// Whether the text holds a phone number, an email address or a link. Digits of every script count, so a number
    /// in Nepali digits is found too.
    /// </summary>
    public static bool AreIn(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = Comparable(value);
        if (Email().IsMatch(text) || Link().IsMatch(text) || JoinedPhone().IsMatch(text))
        {
            return true;
        }

        foreach (var match in SeparatedPhone().EnumerateMatches(text))
        {
            var digits = 0;
            foreach (var character in text.AsSpan(match.Index, match.Length))
            {
                digits += char.IsAsciiDigit(character) ? 1 : 0;
            }

            if (digits >= SeparatedPhoneDigits)
            {
                return true;
            }
        }

        return false;
    }

    // Full-width letters, digits of other scripts and joiners inside a number would otherwise hide it.
    private static string Comparable(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var rune in value.Normalize(NormalizationForm.FormKC).EnumerateRunes())
        {
            if (rune.Value is 0x200C or 0x200D)
            {
                continue;
            }

            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.DecimalDigitNumber)
            {
                text.Append((char)('0' + (int)Rune.GetNumericValue(rune)));
            }
            else
            {
                text.Append(Rune.ToLowerInvariant(rune).ToString());
            }
        }

        return text.ToString();
    }

    // The patterns run without backtracking, so the time is proportional to the length of the text.
    [GeneratedRegex(@"[^\s@]+ ?@ ?[^\s@]+\.[^\s@]{2,}", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    // An address with a scheme or www, a name under a common ending, or a short link with a path. Endings that are also
    // words, such as "me" and "in", count only with a path, so a missing space after a full stop is not taken for a link.
    [GeneratedRegex(@"https?:|www\.|[a-z0-9]\.(com|net|org|np|info|app|dev|xyz|site|online|gg|ly)\b|[a-z0-9]\.[a-z]{2,10}/[^\s]",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"[0-9]{7}", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex JoinedPhone();

    // Up to three separators may stand between two digits, as in "+977 (98) 41 - 23 45 67".
    [GeneratedRegex(@"[0-9]([\s().\-_/\u2010-\u2015*,]{0,3}[0-9]){6,}",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex SeparatedPhone();
}
