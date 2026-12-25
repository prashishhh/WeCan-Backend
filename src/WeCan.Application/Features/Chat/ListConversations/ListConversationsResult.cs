using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Chat.ListConversations;

/// <summary>The outcome of listing chats. Contains no HTTP types.</summary>
public abstract record ListConversationsResult
{
    private ListConversationsResult() { }

    /// <summary>One page, the last active first.</summary>
    public sealed record Found(Page<Conversation> Page) : ListConversationsResult;

    /// <summary>The cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListConversationsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListConversationsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListConversationsResult;
}
