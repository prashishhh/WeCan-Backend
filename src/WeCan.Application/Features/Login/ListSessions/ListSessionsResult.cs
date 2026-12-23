using WeCan.Application.Features.Login.Sessions;

namespace WeCan.Application.Features.Login.ListSessions;

/// <summary>The outcome of listing devices.</summary>
public abstract record ListSessionsResult
{
    private ListSessionsResult() { }

    /// <summary>The account's live sessions, most recently used first.</summary>
    /// <param name="Sessions">The sessions.</param>
    /// <param name="CurrentSessionId">The session making the request.</param>
    public sealed record Found(IReadOnlyList<ActiveSession> Sessions, Guid CurrentSessionId) : ListSessionsResult;

    /// <summary>The caller has no device session or the account is not active.</summary>
    public sealed record Forbidden : ListSessionsResult;
}
