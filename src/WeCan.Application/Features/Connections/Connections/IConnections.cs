using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Connections;

namespace WeCan.Application.Features.Connections.Connections;

/// <summary>Requests between two people and the connections they become.</summary>
/// <remarks>
/// Every change locks the pair of people first, as a block does, so a request, an answer and a block between the same
/// two people never overlap. The notification of a change is saved in the same transaction.
/// </remarks>
public interface IConnections
{
    /// <summary>Asks another person to connect.</summary>
    Task<RequestSending> SendAsync(Guid userId, Guid otherId, Introduction? introduction, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Accepts or declines a request the caller received, or cancels one the caller sent. Accepting opens the chat of the
    /// two people in the same transaction.
    /// </summary>
    Task<RequestAnswer> CloseAsync(Guid userId, Guid requestId, RequestAction action, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Ends a connection of the caller. Repeating it changes nothing.</summary>
    Task<RequestClosing> RemoveAsync(Guid userId, Guid connectionId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// The caller's waiting requests in one direction, the newest first, or null when the account may not use Discovery.
    /// </summary>
    Task<Page<WaitingRequest>?> ListRequestsAsync(Guid userId, RequestDirection direction, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// A request that waits for the caller's answer, or null when there is none with this identifier: it was sent by
    /// the caller, belongs to others, was closed or ran out.
    /// </summary>
    Task<ReceivedRequest?> FindReceivedAsync(Guid userId, Guid requestId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>The caller's connections, the newest first, or null when the account may not use Discovery.</summary>
    Task<Page<ConnectedPerson>?> ListAsync(Guid userId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// Expires requests that nobody answered in time, and removes what is no longer needed from requests that closed
    /// some time ago. Returns the number of rows changed.
    /// </summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>What one of the two people does with a waiting request.</summary>
public enum RequestAction
{
    /// <summary>The recipient agrees.</summary>
    Accept,

    /// <summary>The recipient refuses.</summary>
    Decline,

    /// <summary>The sender takes it back.</summary>
    Cancel
}

/// <summary>Which waiting requests are listed.</summary>
public enum RequestDirection
{
    /// <summary>Requests from others to the caller.</summary>
    Received,

    /// <summary>Requests from the caller to others.</summary>
    Sent
}

/// <summary>The other person, as a list names them.</summary>
/// <param name="UserId">The account.</param>
/// <param name="DisplayName">The name shown to others.</param>
/// <param name="Username">The unique name.</param>
/// <param name="Photo">Where to open their main photo, or null while they have none.</param>
public sealed record PersonName(Guid UserId, string DisplayName, string Username, PhotoLinks? Photo);

/// <summary>A request that waits for an answer.</summary>
/// <param name="Id">The request.</param>
/// <param name="Person">The other person.</param>
/// <param name="Introduction">The sender's words, or null.</param>
/// <param name="SentAt">When it was sent.</param>
/// <param name="ExpiresAt">When it stops waiting.</param>
public sealed record WaitingRequest(Guid Id, PersonName Person, string? Introduction, DateTimeOffset SentAt,
    DateTimeOffset ExpiresAt);

/// <summary>What a person who opens the sender's profile reads of a request to them.</summary>
/// <param name="Introduction">The sender's words, or null.</param>
/// <param name="ExpiresAt">When it stops waiting.</param>
public sealed record ReceivedRequest(string? Introduction, DateTimeOffset ExpiresAt);

/// <summary>One connection of the caller.</summary>
/// <param name="Id">The connection, which keeps the identifier of its request.</param>
/// <param name="Person">The other person.</param>
/// <param name="ConversationId">The chat of the two people.</param>
/// <param name="ConnectedAt">When the request was accepted.</param>
public sealed record ConnectedPerson(Guid Id, PersonName Person, Guid ConversationId, DateTimeOffset ConnectedAt);

/// <summary>The outcome of sending a request, in the database.</summary>
public abstract record RequestSending
{
    private RequestSending() { }

    /// <summary>The request waits for an answer.</summary>
    public sealed record Sent(Guid RequestId, DateTimeOffset ExpiresAt) : RequestSending;

    /// <summary>A request between the two people already waits. Nothing changed.</summary>
    /// <param name="RequestId">The waiting request.</param>
    /// <param name="Direction">Who sent it, seen from the caller.</param>
    public sealed record AlreadyWaiting(Guid RequestId, RequestDirection Direction) : RequestSending;

    /// <summary>The two people are connected already. Nothing changed.</summary>
    public sealed record AlreadyConnected(Guid ConnectionId) : RequestSending;

    /// <summary>The caller is hidden in People. Nothing changed.</summary>
    public sealed record CallerHidden : RequestSending;

    /// <summary>
    /// The person does not exist, is hidden or not active, is blocked either way, or declined this caller for good. The
    /// reason is never told apart. Nothing changed.
    /// </summary>
    public sealed record NotFound : RequestSending;

    /// <summary>The person declined less than 30 days ago. Nothing changed.</summary>
    public sealed record TooSoon : RequestSending;

    /// <summary>The caller sent too many requests. Nothing changed.</summary>
    /// <param name="RetryAfter">How long until another one is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : RequestSending;

    /// <summary>The account may not use Discovery. Nothing changed.</summary>
    public sealed record NotEligible : RequestSending;
}

/// <summary>What became of a request that was accepted, declined or cancelled.</summary>
/// <param name="Outcome">Whether it is as wanted.</param>
/// <param name="ConversationId">The chat of the two people when the request is accepted, otherwise null.</param>
public sealed record RequestAnswer(RequestClosing Outcome, Guid? ConversationId = null);

/// <summary>The outcome of answering, cancelling or ending, in the database.</summary>
public enum RequestClosing
{
    /// <summary>It is as wanted, now or already.</summary>
    Done,

    /// <summary>The request does not wait any more: it was answered otherwise, cancelled or expired.</summary>
    Closed,

    /// <summary>It does not exist for this caller.</summary>
    NotFound,

    /// <summary>The account may not use Discovery.</summary>
    NotEligible
}
