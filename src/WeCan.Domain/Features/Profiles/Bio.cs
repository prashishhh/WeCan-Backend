using System.Globalization;
using System.Text;
using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Profiles;

/// <summary>The short public text of a Discovery profile: 20 to 300 visible characters, without contact details.</summary>
/// <remarks>
/// Contact details are refused so that contact starts only through an accepted request, and so that a phone number or
/// address is never published by mistake.
/// </remarks>
public sealed class Bio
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

    /// <summary>Whether the text holds a phone number, an email address or a link.</summary>
    public bool HasContactDetails() => ContactDetails.AreIn(Value);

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
}
