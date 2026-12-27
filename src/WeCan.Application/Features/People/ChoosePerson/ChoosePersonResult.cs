namespace WeCan.Application.Features.People.ChoosePerson;

/// <summary>The outcome of a choice about a card. Contains no HTTP types.</summary>
public abstract record ChoosePersonResult
{
    private ChoosePersonResult() { }

    /// <summary>The choice is saved, and nobody is told. This says nothing about the other person.</summary>
    public sealed record Saved : ChoosePersonResult;

    /// <summary>The other person wants to connect too. The two are connected, and their chat is open.</summary>
    public sealed record Connected(Guid ConnectionId, Guid ConversationId) : ChoosePersonResult;

    /// <summary>The choice has no known code, or the caller named their own account. Nothing changed.</summary>
    public sealed record Invalid : ChoosePersonResult;

    /// <summary>The two people are connected already. Nothing changed.</summary>
    public sealed record AlreadyConnected(Guid ConnectionId) : ChoosePersonResult;

    /// <summary>A request between the two people waits. Nothing changed.</summary>
    /// <param name="RequestId">The request, to be answered or cancelled instead.</param>
    /// <param name="IsSent">Whether the caller sent it.</param>
    public sealed record RequestWaiting(Guid RequestId, bool IsSent) : ChoosePersonResult;

    /// <summary>The caller has to appear in People first (decision C13). Nothing changed.</summary>
    public sealed record CallerHidden : ChoosePersonResult;

    /// <summary>
    /// The person cannot be seen, whatever the reason, or People or swiping is switched off. Nothing changed.
    /// </summary>
    public sealed record NotFound : ChoosePersonResult;

    /// <summary>The caller made too many choices. Nothing changed.</summary>
    /// <param name="RetryAfter">How long until another one is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : ChoosePersonResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ChoosePersonResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ChoosePersonResult;
}
