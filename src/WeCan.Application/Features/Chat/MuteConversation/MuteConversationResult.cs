namespace WeCan.Application.Features.Chat.MuteConversation;

/// <summary>The outcome of silencing a chat. Contains no HTTP types.</summary>
public abstract record MuteConversationResult
{
    private MuteConversationResult() { }

    /// <summary>The chat is as wanted, now or already.</summary>
    public sealed record Saved : MuteConversationResult;

    /// <summary>The caller has no such chat.</summary>
    public sealed record NotFound : MuteConversationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : MuteConversationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : MuteConversationResult;
}
