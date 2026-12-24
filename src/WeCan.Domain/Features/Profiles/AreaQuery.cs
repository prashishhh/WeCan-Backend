using System.Globalization;
using System.Text;

namespace WeCan.Domain.Features.Profiles;

/// <summary>A checked search text for areas: 2 to 50 characters in any script, with at least two letters.</summary>
public sealed class AreaQuery
{
    /// <summary>The longest search text.</summary>
    public const int MaxLength = 50;

    /// <summary>The fewest letters, so one keystroke does not list most of the country.</summary>
    public const int MinLetters = 2;

    /// <summary>The most areas one search returns.</summary>
    public const int ResultLimit = 20;

    private AreaQuery(string value) => Value = value;

    /// <summary>The trimmed text in Unicode normalization form C.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text is too short or too long, or holds control or unpaired characters.</summary>
    public static AreaQuery? TryCreate(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > MaxLength)
        {
            return null;
        }

        var letters = 0;
        foreach (var rune in input.EnumerateRunes())
        {
            if (rune == Rune.ReplacementChar || Rune.IsControl(rune))
            {
                return null;
            }

            // Nepali vowel signs are marks, so a consonant with its vowel counts as two.
            letters += Rune.IsLetter(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark ? 1 : 0;
        }

        return letters >= MinLetters ? new AreaQuery(input.Trim().Normalize(NormalizationForm.FormC)) : null;
    }
}
