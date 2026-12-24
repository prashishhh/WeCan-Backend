using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Application.Features.Profiles.ListInterests;

/// <summary>The outcome of listing the interests. Contains no HTTP types.</summary>
public abstract record ListInterestsResult
{
    private ListInterestsResult() { }

    /// <summary>The interests on offer, by English name.</summary>
    public sealed record Found(IReadOnlyList<Choice> Items) : ListInterestsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListInterestsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListInterestsResult;
}
