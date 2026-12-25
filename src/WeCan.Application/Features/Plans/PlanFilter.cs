using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Plans;

/// <summary>What the caller narrows a list of activities or events to. An empty part does not narrow it.</summary>
public sealed record PlanFilter
{
    /// <summary>The most categories a filter names.</summary>
    public const int CategoriesMax = 10;

    private PlanFilter() { }

    /// <summary>Plans of one of these categories.</summary>
    public IReadOnlyList<string> Categories { get; private init; } = [];

    /// <summary>Plans in this city or municipality.</summary>
    public string? AreaCode { get; private init; }

    /// <summary>Plans that start at this moment or later.</summary>
    public DateTimeOffset? From { get; private init; }

    /// <summary>Plans that start before this moment.</summary>
    public DateTimeOffset? To { get; private init; }

    /// <summary>Plans of this community, also those for its members when the caller is one.</summary>
    public Guid? CommunityId { get; private init; }

    /// <summary>Plans at this place, where everybody may know that they are there.</summary>
    public Guid? PlaceId { get; private init; }

    /// <summary>Plans with a word that starts with each word of this text.</summary>
    public SearchText? Text { get; private init; }

    /// <summary>
    /// Checks what the app sent. Returns null for a text that cannot be a code or a search, too many categories, or a
    /// range that ends before it starts. A repeated value counts once.
    /// </summary>
    public static PlanFilter? TryCreate(IEnumerable<string>? categories = null, string? areaCode = null,
        DateTimeOffset? from = null, DateTimeOffset? to = null, Guid? communityId = null,
        Guid? placeId = null, string? text = null)
    {
        var words = SearchText.TryCreate(text);
        string[] wanted = [.. (categories ?? []).Distinct(StringComparer.Ordinal)];
        return wanted.Length <= CategoriesMax && wanted.All(DiscoveryProfileRules.IsChoiceCode)
            && (areaCode is null || DiscoveryProfileRules.IsChoiceCode(areaCode)) && !(from >= to)
            && (text is null || words is not null)
                ? new PlanFilter
                {
                    Categories = wanted,
                    AreaCode = areaCode,
                    From = from?.ToUniversalTime(),
                    To = to?.ToUniversalTime(),
                    CommunityId = communityId,
                    PlaceId = placeId,
                    Text = words
                }
                : null;
    }
}
