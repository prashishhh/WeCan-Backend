using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>What the caller narrows the list of opportunities to. An empty part does not narrow it.</summary>
public sealed record OpportunityFilter
{
    /// <summary>The most values that a repeated part takes.</summary>
    public const int ValuesMax = 10;

    private OpportunityFilter() { }

    /// <summary>Listings of one of these categories.</summary>
    public IReadOnlyList<string> Categories { get; private init; } = [];

    /// <summary>Listings that look for at least one of these skills.</summary>
    public IReadOnlyList<string> Skills { get; private init; } = [];

    /// <summary>
    /// Listings that can be done this way. Those that allow both match either one, and <see cref="WorkArrangement.Both"/>
    /// matches only them.
    /// </summary>
    public WorkArrangement? Arrangement { get; private init; }

    /// <summary>Listings in this city or municipality.</summary>
    public string? AreaCode { get; private init; }

    /// <summary>
    /// Whether listings without an area count as well, because they are not tied to one. It matters only with
    /// <see cref="AreaCode"/>.
    /// </summary>
    public bool OrWithoutArea { get; init; }

    /// <summary>Listings of this community.</summary>
    public Guid? CommunityId { get; private init; }

    /// <summary>Listings with a word that starts with each word of this text.</summary>
    public SearchText? Text { get; private init; }

    /// <summary>
    /// Checks what the app sent. Returns null for a text that cannot be a code or a search, an unknown arrangement or too
    /// many values. A repeated value counts once.
    /// </summary>
    public static OpportunityFilter? TryCreate(IEnumerable<string>? categories = null,
        IEnumerable<string>? skills = null, string? arrangement = null, string? areaCode = null,
        Guid? communityId = null, string? text = null)
    {
        var words = SearchText.TryCreate(text);
        var way = OpportunityCodes.ParseArrangement(arrangement);
        return Values(categories) is { } wanted && Values(skills) is { } sought && (arrangement is null || way is not null)
            && (areaCode is null || DiscoveryProfileRules.IsChoiceCode(areaCode))
            && (text is null || words is not null)
                ? new OpportunityFilter
                {
                    Categories = wanted,
                    Skills = sought,
                    Arrangement = way,
                    AreaCode = areaCode,
                    CommunityId = communityId,
                    Text = words
                }
                : null;
    }

    private static string[]? Values(IEnumerable<string>? codes)
    {
        string[] values = [.. (codes ?? []).Distinct(StringComparer.Ordinal)];
        return values.Length <= ValuesMax && values.All(DiscoveryProfileRules.IsChoiceCode) ? values : null;
    }
}
