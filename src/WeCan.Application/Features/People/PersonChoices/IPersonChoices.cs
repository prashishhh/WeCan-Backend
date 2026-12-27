using WeCan.Domain.Features.People;

namespace WeCan.Application.Features.People.PersonChoices;

/// <summary>What people decided about each other's cards.</summary>
/// <remarks>
/// A choice locks the pair of people first, as a request, an answer and a block do. So two people who choose each other at
/// once get one connection, and nothing slips past a block.
/// </remarks>
public interface IPersonChoices
{
    /// <summary>
    /// Saves a choice in place of the one before. When both people want to connect, it connects them, opens their chat and
    /// tells the other one, all in the same transaction.
    /// </summary>
    Task<ChoiceSaving> ChooseAsync(Guid userId, Guid otherId, PersonChoice choice, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Takes back what the caller chose about a person, if anything. A connection that came of it stays. Returns false
    /// when the account may not use Discovery.
    /// </summary>
    Task<bool> UndoAsync(Guid userId, Guid otherId, CancellationToken cancellationToken);

    /// <summary>Removes choices that no longer count. Returns the number of rows removed.</summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>The outcome of a choice, in the database.</summary>
public abstract record ChoiceSaving
{
    private ChoiceSaving() { }

    /// <summary>The choice is saved. This says nothing about the other person.</summary>
    public sealed record Saved : ChoiceSaving;

    /// <summary>Both want to connect, and now they are connected.</summary>
    public sealed record Connected(Guid ConnectionId, Guid ConversationId) : ChoiceSaving;

    /// <summary>The two people are connected already.</summary>
    public sealed record AlreadyConnected(Guid ConnectionId) : ChoiceSaving;

    /// <summary>A request between the two waits, and has to be answered or cancelled instead.</summary>
    public sealed record RequestWaiting(Guid RequestId, bool IsSent) : ChoiceSaving;

    /// <summary>The caller does not appear in People.</summary>
    public sealed record CallerHidden : ChoiceSaving;

    /// <summary>The person cannot be seen by the caller. The reason is never told apart.</summary>
    public sealed record NotFound : ChoiceSaving;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : ChoiceSaving;
}
