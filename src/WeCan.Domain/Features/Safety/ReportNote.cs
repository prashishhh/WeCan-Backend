using System.Globalization;
using System.Text;

namespace WeCan.Domain.Features.Safety;

/// <summary>What the reporting person adds in their own words, for staff only. At most 500 characters.</summary>
/// <remarks>The banned-word filter does not run on it, because a report may have to quote what was said.</remarks>
public sealed class ReportNote
{
    /// <summary>The longest note.</summary>
    public const int MaxLength = 500;

    private ReportNote(string value) => Value = value;

    /// <summary>The trimmed text in Unicode normalization form C, with line feeds as the only line breaks.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text is empty or too long, or holds control, direction-changing or broken characters.</summary>
    public static ReportNote? TryCreate(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > MaxLength)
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
        return normalized.Length <= MaxLength ? new ReportNote(normalized) : null;
    }
}
