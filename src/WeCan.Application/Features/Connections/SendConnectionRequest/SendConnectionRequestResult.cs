using WeCan.Application.Features.Connections.Connections;

namespace WeCan.Application.Features.Connections.SendConnectionRequest;

/// <summary>The outcome of asking someone to connect. Contains no HTTP types.</summary>
public abstract record SendConnectionRequestResult
{
    private SendConnectionRequestResult() { }

    /// <summary>The request waits for an answer.</summary>
    public sealed record Sent(Guid RequestId, DateTimeOffset ExpiresAt) : SendConnectionRequestResult;

    /// <summary>The introduction breaks the text rules. Nothing changed.</summary>
    public sealed record InvalidIntroduction : SendConnectionRequestResult;

    /// <summary>The introduction holds a phone number, an email address or a link. Nothing changed.</summary>
    public sealed record ContactDetails : SendConnectionRequestResult;

    /// <summary>The introduction holds a banned word. Nothing changed.</summary>
    public sealed record TextNotAllowed : SendConnectionRequestResult;

    /// <summary>The caller named their own account. Nothing changed.</summary>
    public sealed record Oneself : SendConnectionRequestResult;

    /// <summary>A request between the two people already waits. Nothing changed.</summary>
    public sealed record AlreadyWaiting(Guid RequestId, RequestDirection Direction) : SendConnectionRequestResult;

    /// <summary>The two people are connected already. Nothing changed.</summary>
    public sealed record AlreadyConnected(Guid ConnectionId) : SendConnectionRequestResult;

    /// <summary>The caller has to appear in People first (decision C13). Nothing changed.</summary>
    public sealed record CallerHidden : SendConnectionRequestResult;

    /// <summary>
    /// The person cannot be asked, whatever the reason, or People is switched off. Nothing changed.
    /// </summary>
    public sealed record NotFound : SendConnectionRequestResult;

    /// <summary>The person declined less than 30 days ago (decision C12). Nothing changed.</summary>
    public sealed record TooSoon : SendConnectionRequestResult;

    /// <summary>The caller sent too many requests. Nothing changed.</summary>
    /// <param name="RetryAfter">How long until another one is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : SendConnectionRequestResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : SendConnectionRequestResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : SendConnectionRequestResult;
}
