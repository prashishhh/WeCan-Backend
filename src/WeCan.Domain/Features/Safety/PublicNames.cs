using System.Text;
using System.Text.RegularExpressions;

namespace WeCan.Domain.Features.Safety;

/// <summary>
/// Reads usernames and display names as a person would, so that a banned or protected word is found behind digits and
/// look-alike characters (decision C40).
/// </summary>
/// <remarks>
/// Only whole words count. A name such as Dikshit or Adminul is therefore never refused for a part of it.
/// </remarks>
public static partial class PublicNames
{
    /// <summary>What everybody sees while a person has to choose a new display name. Nobody can choose it.</summary>
    public const string Placeholder = "WeCan user";

    // Names of the team in Nepali letters, and phrases. Words in Latin letters are found by the pattern below.
    private static readonly BannedWordList Protected = new(
    [
        "we can", "वीक्यान", "विक्यान", "वी क्यान", "एडमिन", "प्रशासक", "मोडरेटर", "आधिकारिक", "सपोर्ट"
    ]);

    /// <summary>
    /// The name as written, then without digits around its words, then with look-alikes as the letters they stand for:
    /// "sh1t_99" is also read as "shit".
    /// </summary>
    public static IReadOnlyList<string> Readings(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        // The compatibility form turns full-width and styled letters and digits into plain ones, and an accented letter
        // into the plain one with a mark. Only the marks of Latin letters go: those of Nepali are part of its words.
        var plain = Accents().Replace(name.Normalize(NormalizationForm.FormKD), "");
        plain = plain.Replace('_', ' ');
        var bare = DigitsAroundWords().Replace(plain, " ");
        return [name, bare, Letters(bare, alsoFirst: false), Letters(plain, alsoFirst: true)];
    }

    /// <summary>Whether the name could be taken for WeCan or somebody on its team.</summary>
    public static bool IsProtected(string name) =>
        Readings(name).Any(reading => !Protected.Allows(reading)
            || Words().Matches(reading).Any(word => TeamWord().IsMatch(word.Value)));

    // A digit or sign at the start of a word can stand for a letter too: "4dmin". At the end it is only a number.
    private static string Letters(string text, bool alsoFirst)
    {
        var letters = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var inside = i < text.Length - 1 && char.IsLetterOrDigit(text[i + 1])
                && (alsoFirst || (i > 0 && char.IsLetterOrDigit(text[i - 1])));
            letters.Append(LookAlike(text[i], inside));
        }

        return letters.ToString();
    }

    // Digits and signs are read as letters only where the caller says. Cyrillic and Greek twins of Latin letters always are.
    private static char LookAlike(char character, bool inside) => char.ToLowerInvariant(character) switch
    {
        '0' when inside => 'o',
        '1' or '!' or '|' when inside => 'i',
        '3' when inside => 'e',
        '4' or '@' when inside => 'a',
        '5' or '$' when inside => 's',
        '7' when inside => 't',
        '\u0430' or '\u03B1' => 'a',
        '\u0441' or '\u03F2' => 'c',
        '\u0501' => 'd',
        '\u0435' or '\u03B5' => 'e',
        '\u0456' or '\u03B9' => 'i',
        '\u043C' => 'm',
        '\u043F' or '\u03B7' => 'n',
        '\u043E' or '\u03BF' => 'o',
        '\u0440' or '\u03C1' => 'p',
        '\u0455' => 's',
        '\u0442' or '\u03C4' => 't',
        '\u0443' or '\u03C5' => 'u',
        '\u0448' or '\u03C9' => 'w',
        var other => other
    };

    // "wecan" at either end of a word, or a word made of nothing but words of the team.
    [GeneratedRegex("""
        ^( wecan\p{L}* | \p{L}*wecan
        | (team|help|desk|center|centre|service|user)*
          (admin|administrator|moderator|official|support|staff|helpdesk|customercare)
          (team|help|desk|center|centre|service|user|admin|administrator|moderator|official|support|staff)* )$
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant
        | RegexOptions.NonBacktracking | RegexOptions.ExplicitCapture)]
    private static partial Regex TeamWord();

    [GeneratedRegex("""[\p{L}\p{M}]+""", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    [GeneratedRegex("""[\u0300-\u036F]""", RegexOptions.CultureInvariant)]
    private static partial Regex Accents();

    [GeneratedRegex("""(?<![\p{L}\p{M}0-9])[0-9]+|[0-9]+(?![\p{L}\p{M}0-9])""", RegexOptions.CultureInvariant)]
    private static partial Regex DigitsAroundWords();
}
