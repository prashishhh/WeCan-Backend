using WeCan.Domain.Features.Profiles;

namespace WeCan.Domain.Features.People;

/// <summary>What the caller narrows People to. An empty part does not narrow it.</summary>
public sealed record PeopleFilter
{
    /// <summary>The youngest age in Discovery.</summary>
    public const int AgeMin = 18;

    /// <summary>The highest age a filter may name.</summary>
    public const int AgeMax = 120;

    private PeopleFilter() { }

    /// <summary>People with at least one of these intents. Without any, the caller's own count.</summary>
    public IReadOnlyList<Intent> Intents { get; private init; } = [];

    /// <summary>People with at least one of these interests.</summary>
    public IReadOnlyList<string> Interests { get; private init; } = [];

    /// <summary>People in this city or municipality.</summary>
    public string? AreaCode { get; private init; }

    /// <summary>People who show an age of at least this many years.</summary>
    public int? MinAge { get; private init; }

    /// <summary>People who show an age of at most this many years.</summary>
    public int? MaxAge { get; private init; }

    /// <summary>People who speak at least one of these languages.</summary>
    public IReadOnlyList<string> Languages { get; private init; } = [];

    /// <summary>
    /// Checks what the app sent. Returns null for an unknown intent, a text that cannot be a code, more values than a
    /// profile holds, or ages that are not a range from 18 to 120. A repeated value counts once.
    /// </summary>
    public static PeopleFilter? TryCreate(IEnumerable<string>? intents = null, IEnumerable<string>? interests = null,
        string? areaCode = null, int? minAge = null, int? maxAge = null, IEnumerable<string>? languages = null)
    {
        Intent?[] wanted = [.. (intents ?? []).Distinct(StringComparer.Ordinal).Select(IntentCodes.Parse)];
        string[] liked = [.. (interests ?? []).Distinct(StringComparer.Ordinal)];
        string[] spoken = [.. (languages ?? []).Distinct(StringComparer.Ordinal)];
        return wanted.All(intent => intent is not null)
            && liked.Length <= DiscoveryProfileRules.InterestsMax && liked.All(DiscoveryProfileRules.IsChoiceCode)
            && spoken.Length <= DiscoveryProfileRules.LanguagesMax && spoken.All(DiscoveryProfileRules.IsChoiceCode)
            && (areaCode is null || DiscoveryProfileRules.IsChoiceCode(areaCode))
            && minAge is null or (>= AgeMin and <= AgeMax) && maxAge is null or (>= AgeMin and <= AgeMax)
            && !(minAge > maxAge)
                ? new PeopleFilter
                {
                    Intents = [.. wanted.Select(intent => intent!.Value)],
                    Interests = liked,
                    AreaCode = areaCode,
                    MinAge = minAge,
                    MaxAge = maxAge,
                    Languages = spoken
                }
                : null;
    }
}
