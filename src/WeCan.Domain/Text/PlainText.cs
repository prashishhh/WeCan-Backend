using System.Globalization;
using System.Text;

namespace WeCan.Domain.Text;

/// <summary>The rules that every free text from a person shares, whatever it is for.</summary>
public static class PlainText
{
    /// <summary>
    /// The trimmed text in Unicode normalization form C, with line feeds as the only line breaks. Returns null when it
    /// is empty or too long, or holds control, direction-changing or broken characters. The joiners that Nepali and
    /// emoji need are allowed.
    /// </summary>
    /// <param name="input">What the person wrote.</param>
    /// <param name="maxLength">The longest accepted text, in stored characters.</param>
    public static string? TryClean(string? input, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > maxLength)
        {
            return null;
        }

        var text = input.Trim().ReplaceLineEndings("\n");
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is not ('\n' or 0x200C or 0x200D) && (rune == Rune.ReplacementChar
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format))
            {
                return null;
            }
        }

        // Form C can lengthen a few rare characters, so the limit is checked again.
        var normalized = text.Normalize(NormalizationForm.FormC);
        return normalized.Length <= maxLength ? normalized : null;
    }

    /// <summary>The same for a text on one line.</summary>
    /// <param name="input">What the person wrote.</param>
    /// <param name="maxLength">The longest accepted text, in stored characters.</param>
    public static string? TryCleanLine(string? input, int maxLength) =>
        TryClean(input, maxLength) is { } text && !text.Contains('\n', StringComparison.Ordinal) ? text : null;

    /// <summary>
    /// The same for a text that may be left out. An empty one is none, and not a wrong one. Returns false for a wrong one.
    /// </summary>
    /// <param name="input">What the person wrote, or null.</param>
    /// <param name="maxLength">The longest accepted text, in stored characters.</param>
    /// <param name="text">The cleaned text, or null when there is none.</param>
    public static bool TryCleanOptional(string? input, int maxLength, out string? text)
    {
        text = TryClean(input, maxLength);
        return text is not null || string.IsNullOrWhiteSpace(input);
    }
}
