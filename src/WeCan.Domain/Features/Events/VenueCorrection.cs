using System.Globalization;
using System.Text;

namespace WeCan.Domain.Features.Events;

/// <summary>
/// Tells a correction of how a venue is written from a change of what it says (decision C47). A correction applies at
/// once, and anything else waits for staff.
/// </summary>
public static class VenueCorrection
{
    /// <summary>
    /// Whether both texts say the same: every letter, number and sign in the same order, and only capitals, spaces and
    /// punctuation differ. Two letters can lead people to another gate, as in "North" and "South", and no list of words
    /// knows every name of a place. A corrected spelling therefore waits too.
    /// </summary>
    /// <param name="approved">The venue as staff last approved it, or as the event went public.</param>
    /// <param name="wanted">The new text.</param>
    public static bool Is(string? approved, string? wanted) =>
        approved is null || wanted is null ? approved is null && wanted is null : Content(approved) == Content(wanted);

    /// <summary>The text without what only formats it.</summary>
    private static string Content(string text)
    {
        var content = new StringBuilder();
        Rune? before = null, beforeThat = null;
        foreach (var rune in text.Normalize(NormalizationForm.FormKC).EnumerateRunes())
        {
            if (!IsFormatting(rune))
            {
                if (Rune.IsDigit(rune))
                {
                    content.Append(Gap(content, before, beforeThat));
                }

                content.Append(Rune.ToLowerInvariant(rune));
            }

            (beforeThat, before) = (before, rune);
        }

        return content.ToString();
    }

    // "Hall 1, 2" is not hall 12, and "Floor -1" is not floor 1. A dash after a letter or a number, as in "Hall-2", or
    // before a space only formats.
    private static string Gap(StringBuilder content, Rune? before, Rune? beforeThat)
    {
        if (before is { } sign && Rune.GetUnicodeCategory(sign) == UnicodeCategory.DashPunctuation
            && (beforeThat is not { } first || IsFormatting(first)))
        {
            return "-";
        }

        var afterNumber = content.Length > 0 && char.IsDigit(content[^1]);
        return afterNumber && before is { } last && !Rune.IsDigit(last) ? " " : "";
    }

    // Signs such as + and arrows can show the way, so they are not formatting.
    private static bool IsFormatting(Rune rune) => Rune.GetUnicodeCategory(rune) is UnicodeCategory.SpaceSeparator
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Control
        or UnicodeCategory.Format or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation
        or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation
        or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation
        or UnicodeCategory.OtherPunctuation;
}
