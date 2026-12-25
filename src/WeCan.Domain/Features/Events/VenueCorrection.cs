using System.Globalization;
using System.Text;

namespace WeCan.Domain.Features.Events;

/// <summary>
/// Tells a small correction of a venue from another venue (decision C47). A correction applies at once, and anything else
/// waits for staff.
/// </summary>
public static class VenueCorrection
{
    /// <summary>How many letters may be added, left out or exchanged.</summary>
    public const int Letters = 2;

    // A shorter name is a different one after two letters.
    private const int ShortestCorrected = 8;

    /// <summary>
    /// Whether the text names the same venue: the same but for case, spaces, punctuation and up to
    /// <see cref="Letters"/> letters. Numbers and single letters, as in "Hall 2" or "Gate B", have to stay.
    /// </summary>
    /// <param name="approved">
    /// The venue as staff last approved it, or as the event went public. Not the present one, because several small steps
    /// could lead anywhere.
    /// </param>
    /// <param name="wanted">The new text.</param>
    public static bool Is(string? approved, string? wanted)
    {
        if (approved is null || wanted is null)
        {
            return approved is null && wanted is null;
        }

        var before = Words(approved);
        var after = Words(wanted);
        var from = string.Concat(before);
        var to = string.Concat(after);
        return from == to || (Math.Min(from.Length, to.Length) >= ShortestCorrected
            && before.Where(IsMarker).SequenceEqual(after.Where(IsMarker)) && Distance(from, to) <= Letters);
    }

    private static bool IsMarker(string word) =>
        word.Any(char.IsDigit) || new StringInfo(word).LengthInTextElements == 1;

    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var character in text.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Append(' '))
        {
            if (char.IsLetterOrDigit(character) || char.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark)
            {
                word.Append(character);
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        return words;
    }

    // The number of single letters to add, leave out or exchange, row by row.
    private static int Distance(string from, string to)
    {
        var above = Enumerable.Range(0, to.Length + 1).ToArray();
        for (var i = 1; i <= from.Length; i++)
        {
            var row = new int[to.Length + 1];
            row[0] = i;
            for (var j = 1; j <= to.Length; j++)
            {
                row[j] = Math.Min(Math.Min(row[j - 1], above[j]) + 1, above[j - 1] + (from[i - 1] == to[j - 1] ? 0 : 1));
            }

            above = row;
        }

        return above[^1];
    }
}
