using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Now.Invitations;

/// <summary>Invitations from visitors to the publisher of a session.</summary>
/// <remarks>
/// Every change locks the pair of people and then the session, as a block does, so an invitation, an answer, a pause and
/// a block never overlap. The notification of a change is saved in the same transaction.
/// </remarks>
public interface INowInvitations
{
    /// <summary>Asks to join a session that the caller may see.</summary>
    Task<InvitationSending> SendAsync(Guid userId, Guid sessionId, NowNote? note, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Accepts or declines an invitation the caller received, or cancels one the caller sent. Accepting hides the session
    /// and opens the chat of the two people in the same transaction. Cancelling an accepted invitation pauses the session,
    /// so that it does not appear again without its publisher's wish, and tells them.
    /// </summary>
    Task<InvitationAnswer> AnswerAsync(Guid userId, Guid invitationId, InvitationAction action, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// The caller's waiting and accepted invitations of sessions that still run, the newest first, or null when the
    /// account may not use Discovery.
    /// </summary>
    Task<Page<NowInvitation>?> ListAsync(Guid userId, RequestDirection direction, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One invitation that a list of the caller holds as well.</summary>
    Task<InvitationOpening> OpenAsync(Guid userId, Guid invitationId, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>What one of the two people does with an invitation.</summary>
public enum InvitationAction
{
    /// <summary>The publisher agrees.</summary>
    Accept,

    /// <summary>The publisher refuses.</summary>
    Decline,

    /// <summary>The sender takes it back.</summary>
    Cancel
}

/// <summary>One invitation, for one of its two people.</summary>
/// <param name="Id">The invitation.</param>
/// <param name="Direction">Whether the caller received or sent it.</param>
/// <param name="SessionId">The session it is for.</param>
/// <param name="Details">What the session says.</param>
/// <param name="Person">The other person.</param>
/// <param name="Contact">What is between the other person and the caller.</param>
/// <param name="Status">Pending or accepted.</param>
/// <param name="Note">The sender's words, or null.</param>
/// <param name="ConversationId">The chat of the two people once it is accepted, otherwise null.</param>
/// <param name="SentAt">When it was sent.</param>
public sealed record NowInvitation(Guid Id, RequestDirection Direction, Guid SessionId, NowDetails Details,
    PersonName Person, PersonContact Contact, NowInvitationStatus Status, string? Note, Guid? ConversationId,
    DateTimeOffset SentAt)
{
    /// <summary>The stable code of the direction.</summary>
    public string DirectionCode => Direction is RequestDirection.Sent ? "sent" : "received";

    /// <summary>The stable code of the state.</summary>
    public string StatusCode => NowCodes.Code(Status);
}

/// <summary>The outcome of opening one invitation, in the database.</summary>
public abstract record InvitationOpening
{
    private InvitationOpening() { }

    /// <summary>The invitation, as the list shows it.</summary>
    public sealed record Found(NowInvitation Invitation) : InvitationOpening;

    /// <summary>No list of the caller holds it now. The reason is never told apart.</summary>
    public sealed record NotFound : InvitationOpening;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : InvitationOpening;
}

/// <summary>The outcome of inviting, in the database.</summary>
public abstract record InvitationSending
{
    private InvitationSending() { }

    /// <summary>The invitation waits for an answer.</summary>
    public sealed record Sent(Guid InvitationId) : InvitationSending;

    /// <summary>The caller invited in this session before, whatever became of it. Nothing changed.</summary>
    public sealed record AlreadyInvited : InvitationSending;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record SessionEnded : InvitationSending;

    /// <summary>The session is hidden at the moment. Nothing changed.</summary>
    public sealed record SessionHidden : InvitationSending;

    /// <summary>The caller has not finished their setup. Nothing changed.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : InvitationSending;

    /// <summary>The caller's profile is hidden. Nothing changed.</summary>
    public sealed record CallerHidden : InvitationSending;

    /// <summary>
    /// The session does not exist for this caller: it is their own or not meant for them, or its publisher is hidden, not
    /// active or blocked either way. The reason is never told apart. Nothing changed.
    /// </summary>
    public sealed record NotFound : InvitationSending;

    /// <summary>The caller sent too many invitations. Nothing changed.</summary>
    /// <param name="RetryAfter">How long until another one is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : InvitationSending;

    /// <summary>The account may not use Discovery. Nothing changed.</summary>
    public sealed record NotEligible : InvitationSending;
}

/// <summary>What became of an invitation that was accepted, declined or cancelled.</summary>
/// <param name="Outcome">Whether it is as wanted.</param>
/// <param name="ConversationId">The chat of the two people when it is accepted, otherwise null.</param>
public sealed record InvitationAnswer(InvitationClosing Outcome, Guid? ConversationId = null);

/// <summary>The outcome of answering or cancelling, in the database.</summary>
public enum InvitationClosing
{
    /// <summary>It is as wanted, now or already.</summary>
    Done,

    /// <summary>The invitation does not wait any more. Nothing changed.</summary>
    Closed,

    /// <summary>The session is over. Nothing changed.</summary>
    SessionEnded,

    /// <summary>The session is paused, so nothing can be accepted. Nothing changed.</summary>
    SessionPaused,

    /// <summary>Another invitation is accepted (decision C15). Nothing changed.</summary>
    SessionMatched,

    /// <summary>It does not exist for this caller. Nothing changed.</summary>
    NotFound,

    /// <summary>The account may not use Discovery.</summary>
    NotEligible
}
