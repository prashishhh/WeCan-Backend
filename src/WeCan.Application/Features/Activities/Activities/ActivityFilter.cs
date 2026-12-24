using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Activities.Activities;

/// <summary>What the caller narrows the list to. An empty part does not narrow it.</summary>
public sealed record ActivityFilter
{
    /// <summary>The most categories a filter names.</summary>
    public const int CategoriesMax = 10;

    private ActivityFilter() { }

    /// <summary>Activities of one of these categories.</summary>
    public IReadOnlyList<string> Categories { get; private init; } = [];

    /// <summary>Activities in this city or municipality.</summary>
    public string? AreaCode { get; private init; }

    /// <summary>Activities that start at this moment or later.</summary>
    public DateTimeOffset? From { get; private init; }

    /// <summary>Activities that start before this moment.</summary>
    public DateTimeOffset? To { get; private init; }

    /// <summary>Activities of this community, also those for its members when the caller is one.</summary>
    public Guid? CommunityId { get; private init; }

    /// <summary>
    /// Checks what the app sent. Returns null for a text that cannot be a code, too many categories, or a range that
    /// ends before it starts. A repeated value counts once.
    /// </summary>
    public static ActivityFilter? TryCreate(IEnumerable<string>? categories = null, string? areaCode = null,
        DateTimeOffset? from = null, DateTimeOffset? to = null, Guid? communityId = null)
    {
        string[] wanted = [.. (categories ?? []).Distinct(StringComparer.Ordinal)];
        return wanted.Length <= CategoriesMax && wanted.All(DiscoveryProfileRules.IsChoiceCode)
            && (areaCode is null || DiscoveryProfileRules.IsChoiceCode(areaCode)) && !(from >= to)
                ? new ActivityFilter
                {
                    Categories = wanted,
                    AreaCode = areaCode,
                    From = from?.ToUniversalTime(),
                    To = to?.ToUniversalTime(),
                    CommunityId = communityId
                }
                : null;
    }
}
