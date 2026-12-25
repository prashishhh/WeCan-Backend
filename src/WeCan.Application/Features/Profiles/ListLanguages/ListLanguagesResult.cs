using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Application.Features.Profiles.ListLanguages;

/// <summary>The outcome of listing the languages. Contains no HTTP types.</summary>
public abstract record ListLanguagesResult
{
    private ListLanguagesResult() { }

    /// <summary>The languages on offer, by English name.</summary>
    public sealed record Found(IReadOnlyList<Choice> Items) : ListLanguagesResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListLanguagesResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListLanguagesResult;
}
