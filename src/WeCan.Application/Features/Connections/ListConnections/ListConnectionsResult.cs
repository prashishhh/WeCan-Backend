using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Connections.ListConnections;

/// <summary>The outcome of listing connections. Contains no HTTP types.</summary>
public abstract record ListConnectionsResult
{
    private ListConnectionsResult() { }

    /// <summary>One page of the list, the newest first.</summary>
    public sealed record Found(Page<ConnectedPerson> Page) : ListConnectionsResult;

    /// <summary>The cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListConnectionsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListConnectionsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListConnectionsResult;
}
