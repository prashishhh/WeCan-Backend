using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Now.BrowseNowSessions;

/// <summary>The outcome of browsing sessions. Contains no HTTP types.</summary>
public abstract record BrowseNowSessionsResult
{
    private BrowseNowSessionsResult() { }

    /// <summary>One page of the list, the newest first.</summary>
    public sealed record Found(Page<NowCard> Page) : BrowseNowSessionsResult;

    /// <summary>The cursor or the limit is not valid.</summary>
    public sealed record Invalid : BrowseNowSessionsResult;

    /// <summary>The caller has to finish their own setup first. Holds the codes of the empty fields.</summary>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : BrowseNowSessionsResult;

    /// <summary>WE CAN NOW is switched off.</summary>
    public sealed record NotFound : BrowseNowSessionsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : BrowseNowSessionsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : BrowseNowSessionsResult;
}
