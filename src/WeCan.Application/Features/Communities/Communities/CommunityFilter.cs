using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>What the caller narrows the list to. An empty part does not narrow it.</summary>
public sealed record CommunityFilter
{
    /// <summary>The most categories a filter names.</summary>
    public const int CategoriesMax = 10;

    private CommunityFilter() { }

    /// <summary>Communities of one of these categories.</summary>
    public IReadOnlyList<string> Categories { get; private init; } = [];

    /// <summary>Communities of this city or municipality.</summary>
    public string? AreaCode { get; private init; }

    /// <summary>
    /// Whether communities without an area count as well, because they are not tied to one. It matters only with
    /// <see cref="AreaCode"/>.
    /// </summary>
    public bool OrWithoutArea { get; init; }

    /// <summary>Communities of this scope.</summary>
    public CommunityScope? Scope { get; private init; }

    /// <summary>Communities with a word that starts with each word of this text.</summary>
    public SearchText? Text { get; private init; }

    /// <summary>
    /// Checks what the app sent. Returns null for a text that cannot be a code or a search, an unknown scope or too many
    /// categories. A repeated value counts once.
    /// </summary>
    public static CommunityFilter? TryCreate(IEnumerable<string>? categories = null, string? areaCode = null,
        string? scope = null, string? text = null)
    {
        var words = SearchText.TryCreate(text);
        string[] wanted = [.. (categories ?? []).Distinct(StringComparer.Ordinal)];
        var parsed = CommunityCodes.ParseScope(scope);
        return wanted.Length <= CategoriesMax && wanted.All(DiscoveryProfileRules.IsChoiceCode)
            && (areaCode is null || DiscoveryProfileRules.IsChoiceCode(areaCode))
            && (scope is null || parsed is not null) && (text is null || words is not null)
                ? new CommunityFilter { Categories = wanted, AreaCode = areaCode, Scope = parsed, Text = words }
                : null;
    }
}
