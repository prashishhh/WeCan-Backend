using WeCan.Application.Features.Chat.Conversations;

namespace WeCan.Application.Features.Chat.GetConversation;

/// <summary>The outcome of opening a chat. Contains no HTTP types.</summary>
public abstract record GetConversationResult
{
    private GetConversationResult() { }

    /// <summary>The chat.</summary>
    public sealed record Found(Conversation Conversation) : GetConversationResult;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : GetConversationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : GetConversationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : GetConversationResult;
}
