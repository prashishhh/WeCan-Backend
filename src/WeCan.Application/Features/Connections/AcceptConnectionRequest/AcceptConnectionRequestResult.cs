namespace WeCan.Application.Features.Connections.AcceptConnectionRequest;

/// <summary>The outcome of accepting a request. Contains no HTTP types.</summary>
public abstract record AcceptConnectionRequestResult
{
    private AcceptConnectionRequestResult() { }

    /// <summary>The two people are connected, now or already.</summary>
    /// <param name="ConversationId">Their chat.</param>
    public sealed record Accepted(Guid ConversationId) : AcceptConnectionRequestResult;

    /// <summary>The request was answered otherwise, cancelled or expired. Nothing changed.</summary>
    public sealed record Closed : AcceptConnectionRequestResult;

    /// <summary>The caller has no such request. Nothing changed.</summary>
    public sealed record NotFound : AcceptConnectionRequestResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : AcceptConnectionRequestResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : AcceptConnectionRequestResult;
}
