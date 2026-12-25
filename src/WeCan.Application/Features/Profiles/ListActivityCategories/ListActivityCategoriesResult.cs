using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Application.Features.Profiles.ListActivityCategories;

/// <summary>The outcome of listing the categories. Contains no HTTP types.</summary>
public abstract record ListActivityCategoriesResult
{
    private ListActivityCategoriesResult() { }

    /// <summary>The categories on offer, by English name.</summary>
    public sealed record Found(IReadOnlyList<Choice> Items) : ListActivityCategoriesResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListActivityCategoriesResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListActivityCategoriesResult;
}
