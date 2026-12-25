using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.People.BrowsePeople;

/// <summary>The outcome of browsing people. Contains no HTTP types.</summary>
public abstract record BrowsePeopleResult
{
    private BrowsePeopleResult() { }

    /// <summary>One page of the list, the best fitting first. It never says how many people there are.</summary>
    public sealed record Found(RankedPage<PersonCard> Page) : BrowsePeopleResult;

    /// <summary>A part of the filter, the cursor or the limit is not valid.</summary>
    public sealed record Invalid : BrowsePeopleResult;

    /// <summary>People is switched off.</summary>
    public sealed record NotFound : BrowsePeopleResult;

    /// <summary>The caller has to finish their own setup first.</summary>
    /// <param name="Missing">Codes of the fields that are still empty.</param>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : BrowsePeopleResult;

    /// <summary>The caller read very many pages.</summary>
    /// <param name="RetryAfter">When the list can be read again.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : BrowsePeopleResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : BrowsePeopleResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : BrowsePeopleResult;
}
