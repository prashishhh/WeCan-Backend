namespace WeCan.Application.Features.Chat.LeaveConversation;

/// <summary>The outcome of leaving a chat. Contains no HTTP types.</summary>
public abstract record LeaveConversationResult
{
    private LeaveConversationResult() { }

    /// <summary>The caller is not in the chat any more, now or already.</summary>
    public sealed record Left : LeaveConversationResult;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : LeaveConversationResult;

    /// <summary>The chat of an activity is still open. The caller leaves the activity instead.</summary>
    public sealed record ActivityOpen : LeaveConversationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : LeaveConversationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : LeaveConversationResult;
}
