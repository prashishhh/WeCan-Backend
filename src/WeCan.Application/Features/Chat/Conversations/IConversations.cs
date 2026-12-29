using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;

namespace WeCan.Application.Features.Chat.Conversations;

/// <summary>The chats of a person and their messages. Other features open and close chats, and only members use them.</summary>
/// <remarks>
/// Every change locks the chat first, so messages get numbers without gaps, and none slips in after a block or a
/// leaving member. A chat the caller is not in, or left, does not exist for them.
/// </remarks>
public interface IConversations
{
    /// <summary>
    /// The caller's chats, the last active first, or null when the account may not use Discovery.
    /// </summary>
    Task<Page<Conversation>?> ListAsync(Guid userId, PageRequest page, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>One chat of the caller.</summary>
    Task<ConversationReading> GetAsync(Guid userId, Guid conversationId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>A part of the messages of one chat of the caller.</summary>
    Task<MessageReading> ReadAsync(Guid userId, Guid conversationId, MessageRange range,
        CancellationToken cancellationToken);

    /// <summary>
    /// Sends a message, which the caller has then also read. A message sent again with the same identifier of the app
    /// is stored once, and the first one is returned.
    /// </summary>
    Task<MessageSending> SendAsync(Guid userId, Guid conversationId, Guid clientMessageId, MessageText text,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the text of a message of the caller for everyone, also in a closed chat. The message keeps its place.
    /// Repeating it changes nothing.
    /// </summary>
    Task<ConversationChange> DeleteMessageAsync(Guid userId, Guid conversationId, Guid messageId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Tells the other people in the chat that the caller is typing, and stores nothing. Nobody is told when the chat is
    /// closed or not the caller's, and in a group nobody with a block between them and the caller.
    /// </summary>
    Task SignalTypingAsync(Guid userId, Guid conversationId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Remembers whether the caller wants no alerts on the phone about this chat.</summary>
    Task<ConversationChange> SetMutedAsync(Guid userId, Guid conversationId, bool isMuted, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Remembers that the caller read the chat up to a message. It never goes back.</summary>
    Task<ConversationChange> MarkReadAsync(Guid userId, Guid conversationId, long sequence, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Takes the caller out of a chat. Repeating it changes nothing.</summary>
    Task<ConversationChange> LeaveAsync(Guid userId, Guid conversationId, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>A chat as one member sees it.</summary>
/// <param name="Id">The chat.</param>
/// <param name="Person">The other person of a private chat, or null when their account was deleted.</param>
/// <param name="Activity">The activity of a group chat, or null for a private one.</param>
/// <param name="Links">Every way the two people met, the first one first. It includes those that ended.</param>
/// <param name="LastMessage">The newest message, or null while nobody wrote.</param>
/// <param name="UnreadCount">How many messages the member has not read, without those that were deleted.</param>
/// <param name="CanSend">Whether it accepts new messages now. The reason why not is never given.</param>
/// <param name="ClosesAt">When it stops accepting messages, or null when no end is set or it is closed.</param>
/// <param name="LastActivityAt">When it was opened or last written to.</param>
/// <param name="IsMuted">Whether the member gets no alerts on the phone about it. Nobody else is told.</param>
public sealed record Conversation(Guid Id, ChatPerson? Person, ChatActivity? Activity,
    IReadOnlyList<ChatLinkKind> Links, Message? LastMessage, long UnreadCount, bool CanSend, DateTimeOffset? ClosesAt,
    DateTimeOffset LastActivityAt, bool IsMuted)
{
    /// <summary>The stable code of what kind of chat it is.</summary>
    public string KindCode => Activity is null ? "private" : "activity";

    /// <summary>The stable codes of <see cref="Links"/>, as the app reads them.</summary>
    public IReadOnlyList<string> MetThrough => [.. Links.Select(ChatRules.Code)];
}

/// <summary>The activity a group chat belongs to.</summary>
/// <param name="ActivityId">The activity, or null when it was deleted with its host's account or removed by staff.</param>
/// <param name="Title">Its title as it is now, or null in the same cases.</param>
public sealed record ChatActivity(Guid? ActivityId, string? Title);

/// <summary>A person in a chat.</summary>
/// <param name="UserId">The account.</param>
/// <param name="DisplayName">The name shown to others, as it is now.</param>
/// <param name="Username">The unique name.</param>
/// <param name="Photo">Where to open their main photo, or null while the chat is closed or they have none.</param>
public sealed record ChatPerson(Guid UserId, string DisplayName, string Username, PhotoLinks? Photo);

/// <summary>One message.</summary>
/// <param name="Id">The message.</param>
/// <param name="Sequence">Its place in the chat, starting at 1 and without gaps.</param>
/// <param name="SenderId">Who wrote it, or null when that account was deleted.</param>
/// <param name="SenderName">Their display name as it is now, or null in the same case.</param>
/// <param name="Text">What was written, or null when it is gone: the sender or staff removed it, or the account ended.</param>
/// <param name="SentAt">When the server stored it.</param>
/// <param name="IsDeleted">Whether its sender deleted it.</param>
public sealed record Message(Guid Id, long Sequence, Guid? SenderId, string? SenderName, string? Text,
    DateTimeOffset SentAt, bool IsDeleted);

/// <summary>A part of a chat, in the order it was written.</summary>
/// <param name="Messages">The messages.</param>
/// <param name="HasMore">Whether more follow in the direction asked for.</param>
public sealed record MessagePage(IReadOnlyList<Message> Messages, bool HasMore);

/// <summary>Which part of a chat is read: the newest messages, those before a place, or those after one.</summary>
/// <param name="Before">Reads the messages just before this place, for older ones. Null when not asked for.</param>
/// <param name="After">Reads the messages just after this place, to catch up. Null when not asked for.</param>
/// <param name="Limit">The most messages to return.</param>
public sealed record MessageRange(long? Before, long? After, int Limit)
{
    /// <summary>Checks what the app sent. Returns null for both directions at once, or a place or limit out of range.</summary>
    public static MessageRange? TryCreate(long? before, long? after, int? limit) =>
        (before is null || after is null) && before is null or >= 1 && after is null or >= 0
            && limit is null or (>= 1 and <= PageRequest.MaxLimit)
            ? new MessageRange(before, after, limit ?? PageRequest.DefaultLimit)
            : null;

    /// <summary>How many messages a query asks for: one more than the limit, which shows whether more follow.</summary>
    public int Fetch => Limit + 1;

    /// <summary>Builds the part from the messages a query found, the nearest to the asked place first.</summary>
    public MessagePage ToPage(IReadOnlyList<Message> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        var kept = found.Take(Limit);
        return new MessagePage([.. After is null ? kept.Reverse() : kept], found.Count > Limit);
    }
}

/// <summary>The outcome of reading one chat, in the database.</summary>
public abstract record ConversationReading
{
    private ConversationReading() { }

    /// <summary>The chat.</summary>
    public sealed record Found(Conversation Conversation) : ConversationReading;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : ConversationReading;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : ConversationReading;
}

/// <summary>The outcome of reading messages, in the database.</summary>
public abstract record MessageReading
{
    private MessageReading() { }

    /// <summary>The part that was asked for.</summary>
    public sealed record Found(MessagePage Page) : MessageReading;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : MessageReading;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : MessageReading;
}

/// <summary>The outcome of sending a message, in the database.</summary>
public abstract record MessageSending
{
    private MessageSending() { }

    /// <summary>The message is stored, now or by an earlier attempt.</summary>
    public sealed record Sent(Message Message) : MessageSending;

    /// <summary>The chat accepts no messages any more. Nothing changed.</summary>
    public sealed record Closed : MessageSending;

    /// <summary>The caller sent too many messages. Nothing changed.</summary>
    /// <param name="RetryAfter">How long until another one is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : MessageSending;

    /// <summary>The caller has no such chat. Nothing changed.</summary>
    public sealed record NotFound : MessageSending;

    /// <summary>The account may not use Discovery. Nothing changed.</summary>
    public sealed record NotEligible : MessageSending;
}

/// <summary>The outcome of another change by one member, in the database.</summary>
public enum ConversationChange
{
    /// <summary>It is as wanted, now or already.</summary>
    Done,

    /// <summary>The caller has no such chat.</summary>
    NotFound,

    /// <summary>The account may not use Discovery.</summary>
    NotEligible,

    /// <summary>The chat belongs to an activity and is still open. Its members leave the activity instead.</summary>
    ActivityOpen
}
