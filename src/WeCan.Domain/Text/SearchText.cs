using System.Globalization;
using System.Text;

namespace WeCan.Domain.Text;

/// <summary>
/// What a person typed to find something: up to 100 characters in any script, with at least two letters. It can say
/// something about the person, so it is never logged or kept.
/// </summary>
public sealed class SearchText
{
    /// <summary>The longest text.</summary>
    public const int MaxLength = 100;

    /// <summary>The fewest letters, so one keystroke does not list half of what there is.</summary>
    public const int MinLetters = 2;

    private SearchText(string value) => Value = value;

    /// <summary>The trimmed text in Unicode normalization form C.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text is too short or too long, or holds control or unpaired characters.</summary>
    public static SearchText? TryCreate(string? input) =>
        Clean(input, MaxLength) is { } text ? new SearchText(text) : null;

    /// <summary>The trimmed and normalized text of a search, or null when it cannot be one.</summary>
    internal static string? Clean(string? input, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > maxLength)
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

        return letters >= MinLetters ? input.Trim().Normalize(NormalizationForm.FormC) : null;
    }
}
