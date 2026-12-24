namespace WeCan.Application.Features.Chat.MarkConversationRead;

/// <summary>The outcome of marking a chat as read. Contains no HTTP types.</summary>
public abstract record MarkConversationReadResult
{
    private MarkConversationReadResult() { }

    /// <summary>The chat is read up to that message, or further already.</summary>
    public sealed record Marked : MarkConversationReadResult;

    /// <summary>The place is not valid.</summary>
    public sealed record Invalid : MarkConversationReadResult;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : MarkConversationReadResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : MarkConversationReadResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : MarkConversationReadResult;
}
