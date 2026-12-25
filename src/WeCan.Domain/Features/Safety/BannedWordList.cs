using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace WeCan.Domain.Features.Safety;

/// <summary>
/// Finds banned words and phrases in a public text (decision C23). Only whole words match, so a harmless word that
/// contains a banned one is allowed.
/// </summary>
/// <remarks>
/// Letter case, accents, full-width forms, joiners and the Nepali letters often written for each other make no
/// difference, nor do spaces and signs between words or between the single letters of a spelled-out word. The list stops
/// ordinary misuse. It cannot understand meaning, so reports and staff remain the second line of defence.
/// </remarks>
public sealed class BannedWordList
{
    /// <summary>The fewest letters a spelled-out word needs, so ordinary initials are not joined into a word.</summary>
    private const int SpelledOutMinLetters = 3;

    private readonly FrozenSet<string> phrases;
    private readonly int longestPhrase;
    private readonly int longestWord;

    /// <summary>Prepares the list. An entry without any letter or digit is ignored.</summary>
    public BannedWordList(IEnumerable<string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var words = entries.Select(Words).Where(entry => entry.Count > 0).ToList();
        phrases = words.Select(entry => string.Join(' ', entry)).ToFrozenSet(StringComparer.Ordinal);
        longestPhrase = words.Select(entry => entry.Count).DefaultIfEmpty(0).Max();
        longestWord = words.Where(entry => entry.Count == 1).Select(entry => Letters(entry[0])).DefaultIfEmpty(0).Max();
    }

    /// <summary>Whether the text holds none of the banned words and phrases.</summary>
    public bool Allows(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = Words(text);
        for (var start = 0; start < words.Count; start++)
        {
            if (HasPhraseAt(words, start) || HasSpelledOutWordAt(words, start))
            {
                return false;
            }
        }

        return true;
    }

    private bool HasPhraseAt(List<string> words, int start)
    {
        var phrase = new StringBuilder();
        for (var length = 1; length <= longestPhrase && start + length <= words.Count; length++)
        {
            phrase.Append(length == 1 ? "" : " ").Append(words[start + length - 1]);
            if (phrases.Contains(phrase.ToString()))
            {
                return true;
            }
        }

        return false;
    }

    // "b a d" and "b.a.d" reach this point as three words of one letter each.
    private bool HasSpelledOutWordAt(List<string> words, int start)
    {
        var word = new StringBuilder();
        for (var length = 1; length <= longestWord && start + length <= words.Count
            && Letters(words[start + length - 1]) == 1; length++)
        {
            word.Append(words[start + length - 1]);
            if (length >= SpelledOutMinLetters && phrases.Contains(word.ToString()))
            {
                return true;
            }
        }

        return false;
    }

    // A letter with its vowel sign counts as one, as a reader sees it.
    private static int Letters(string word) => new StringInfo(word).LengthInTextElements;

    /// <summary>Splits a text into words in one comparable form.</summary>
    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        // The compatibility form turns full-width and styled letters into plain ones and separates accents.
        foreach (var rune in text.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            if (rune.Value is 0x200C or 0x200D or (>= 0x0300 and <= 0x036F))
            {
                continue;
            }

            if (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark)
            {
                word.Append(Comparable(Rune.ToLowerInvariant(rune)).ToString());
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    // Nepali spelling commonly swaps these letters. The area search treats them as equal in the same way.
    private static Rune Comparable(Rune rune) => rune.Value switch
    {
        0x0901 => new Rune(0x0902),
        0x0935 => new Rune(0x092C),
        0x0940 => new Rune(0x093F),
        0x0942 => new Rune(0x0941),
        0x0908 => new Rune(0x0907),
        0x090A => new Rune(0x0909),
        0x0936 or 0x0937 => new Rune(0x0938),
        _ => rune
    };
}
