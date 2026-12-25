using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Application.Features.Profiles.SearchAreas;

/// <summary>The outcome of searching the areas. Contains no HTTP types.</summary>
public abstract record SearchAreasResult
{
    private SearchAreasResult() { }

    /// <summary>The best matches, at most twenty. Empty when no name matches.</summary>
    public sealed record Found(IReadOnlyList<AreaChoice> Items) : SearchAreasResult;

    /// <summary>The search text has fewer than two letters or more than fifty characters.</summary>
    public sealed record Invalid : SearchAreasResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : SearchAreasResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : SearchAreasResult;
}
