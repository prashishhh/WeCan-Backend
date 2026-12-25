using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Connections.ListConnectionRequests;

/// <summary>The outcome of listing waiting requests. Contains no HTTP types.</summary>
public abstract record ListConnectionRequestsResult
{
    private ListConnectionRequestsResult() { }

    /// <summary>One page of the list, the newest first.</summary>
    public sealed record Found(Page<WaitingRequest> Page) : ListConnectionRequestsResult;

    /// <summary>The direction, the cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListConnectionRequestsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListConnectionRequestsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListConnectionRequestsResult;
}
