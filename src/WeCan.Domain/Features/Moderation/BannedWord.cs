using System.Text;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Moderation;

/// <summary>One entry of the banned word list: a word or a short phrase in English or Nepali (decision C23).</summary>
public sealed class BannedWord
{
    /// <summary>The longest entry.</summary>
    public const int MaxLength = 60;

    // A single letter would refuse almost every text.
    private const int MinLetters = 2;

    private BannedWord(string text, string language) => (Text, Language) = (text, language);

    /// <summary>The entry in lowercase, on one line, with single spaces.</summary>
    public string Text { get; }

    /// <summary><c>en</c> or <c>ne</c>. It only sorts the list: every entry applies to every text.</summary>
    public string Language { get; }

    /// <summary>Returns null when the text has fewer than two letters or digits, is too long or holds unusable characters.</summary>
    public static BannedWord? TryCreate(string? text, string? language)
    {
        if (language is not ("en" or "ne") || PlainText.TryClean(text, MaxLength) is not { } clean)
        {
            return null;
        }

        var word = string.Join(' ', clean.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();
        return word.Length <= MaxLength && word.EnumerateRunes().Count(Rune.IsLetterOrDigit) >= MinLetters
            && !new BannedWordList([word]).Allows(word) ? new BannedWord(word, language) : null;
    }
}
