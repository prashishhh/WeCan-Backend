using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Places.Places;

/// <summary>What the caller narrows the list of places to. An empty part does not narrow it.</summary>
public sealed record PlaceFilter
{
    /// <summary>The most categories a filter names.</summary>
    public const int CategoriesMax = 10;

    private PlaceFilter() { }

    /// <summary>Places of one of these categories.</summary>
    public IReadOnlyList<string> Categories { get; private init; } = [];

    /// <summary>Places in this city or municipality.</summary>
    public string? AreaCode { get; private init; }

    /// <summary>
    /// Checks what the app sent. Returns null for a text that cannot be a code and for too many categories. A repeated
    /// value counts once.
    /// </summary>
    public static PlaceFilter? TryCreate(IEnumerable<string>? categories = null, string? areaCode = null)
    {
        string[] wanted = [.. (categories ?? []).Distinct(StringComparer.Ordinal)];
        return wanted.Length <= CategoriesMax && wanted.All(DiscoveryProfileRules.IsChoiceCode)
            && (areaCode is null || DiscoveryProfileRules.IsChoiceCode(areaCode))
                ? new PlaceFilter { Categories = wanted, AreaCode = areaCode }
                : null;
    }
}
