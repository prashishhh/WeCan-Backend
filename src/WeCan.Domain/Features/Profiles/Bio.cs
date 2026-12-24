using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WeCan.Domain.Features.Profiles;

/// <summary>The short public text of a Discovery profile: 20 to 300 visible characters, without contact details.</summary>
/// <remarks>
/// Contact details are refused so that contact starts only through an accepted request, and so that a phone number or
/// address is never published by mistake. The check is a safeguard against ordinary writing, not proof that a
/// determined person cannot hide a number in words; reports and staff handle that.
/// </remarks>
public sealed partial class Bio
{
    /// <summary>The shortest bio, counted in visible characters.</summary>
    public const int MinLength = 20;

    /// <summary>The longest bio, counted in visible characters.</summary>
    public const int MaxLength = 300;

    /// <summary>
    /// The longest bio in stored characters. One visible character can hold any number of combining marks, so the
    /// visible length alone would not bound the size.
    /// </summary>
    public const int StoredMaxLength = 1000;

    /// <summary>A phone number has at least this many digits when other characters separate them.</summary>
    private const int SeparatedPhoneDigits = 9;

    private Bio(string value) => Value = value;

    /// <summary>The text in Unicode normalization form C, trimmed, with line feeds as the only line breaks.</summary>
    public string Value { get; }

    /// <summary>
    /// Returns null when the text breaks the length rules or holds control, direction-changing or other invisible
    /// characters. Line breaks and the joiners that Nepali and emoji need are allowed.
    /// </summary>
    public static Bio? TryCreate(string? input)
    {
        // A longer raw text is refused before any work that grows with its length.
        if (string.IsNullOrWhiteSpace(input) || input.Length > StoredMaxLength * 2)
        {
            return null;
        }

        var text = input.Trim().ReplaceLineEndings("\n");
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is '\n' or 0x200C or 0x200D)
            {
                continue;
            }

            if (rune == Rune.ReplacementChar || rune.Value is 0x115F or 0x1160 or 0x2800 or 0x3164 or 0xFFA0
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                    or UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse)
            {
                return null;
            }
        }

        var normalized = text.Normalize(NormalizationForm.FormC);
        return normalized.Length <= StoredMaxLength && VisibleLength(normalized) is >= MinLength and <= MaxLength
            ? new Bio(normalized)
            : null;
    }

    /// <summary>
    /// Whether the text holds a phone number, an email address or a link. Digits of every script count, so a number
    /// in Nepali digits is found too.
    /// </summary>
    public bool HasContactDetails()
    {
        var text = Comparable(Value);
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

    // Spaces do not count towards the minimum, so blank padding cannot stand in for a text.
    private static int VisibleLength(string text)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        var (all, visible) = (0, 0);
        while (elements.MoveNext())
        {
            all++;
            visible += string.IsNullOrWhiteSpace(elements.GetTextElement()) ? 0 : 1;
        }

        return visible < MinLength ? visible : all;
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
