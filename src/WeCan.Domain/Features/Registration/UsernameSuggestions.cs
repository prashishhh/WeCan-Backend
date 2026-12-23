using System.Text;

namespace WeCan.Domain.Features.Registration;

/// <summary>Builds a bounded, ordered candidate set for a single availability lookup.</summary>
public static class UsernameSuggestions
{
    public const int ResultLimit = 5;

    /// <summary>Uses only the confirmed name. A name without Latin letters gets neutral alternatives.</summary>
    public static IReadOnlyList<Username> Candidates(string fullName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        var candidates = new List<Username>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string value)
        {
            if (Username.TryCreate(value) is { } candidate && seen.Add(candidate.Value))
            {
                candidates.Add(candidate);
            }
        }

        var words = fullName.Normalize(NormalizationForm.FormD).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new string(word.Where(char.IsAsciiLetter).ToArray()))
            .Where(word => word.Length > 0).ToArray();
        var stem = "river";
        if (words.Length > 0)
        {
            stem = string.Concat(words);
            Add(stem);
            if (words.Length > 1)
            {
                Add($"{words[0]}.{words[^1]}");
                Add($"{words[0]}_{words[^1]}");
                Add($"{words[0][0]}{words[^1]}");
                Add($"{words[0]}{words[^1][0]}");
            }
        }

        // Fixed suffixes keep retries stable. Never derive digits from a birthday or a contact.
        foreach (var suffix in new[] { "trail", "sky", "peak", "lake", "pine", "sun", "path", "cloud" })
        {
            var prefix = stem[..Math.Min(stem.Length, Username.MaxLength - suffix.Length - 1)];
            Add($"{prefix}.{suffix}");
            Add($"{prefix}_{suffix}");
            Add($"{prefix}{suffix}");
        }

        return candidates;
    }
}
