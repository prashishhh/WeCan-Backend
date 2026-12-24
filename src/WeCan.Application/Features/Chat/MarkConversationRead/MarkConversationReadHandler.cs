using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Chat.MarkConversationRead;

/// <summary>Remembers how far the caller has read a chat, which clears its unread count. The other person is not told.</summary>
public sealed class MarkConversationReadHandler(ICurrentCaller caller, IConversations conversations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="conversationId">The chat.</param>
    /// <param name="sequence">The last message the person has seen.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<MarkConversationReadResult> HandleAsync(Guid conversationId, long sequence,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new MarkConversationReadResult.Forbidden();
        }

        if (sequence < 1)
        {
            return new MarkConversationReadResult.Invalid();
        }

        return await conversations.MarkReadAsync(account.UserId, conversationId, sequence, clock.GetUtcNow(),
            cancellationToken) switch
        {
            ConversationChange.Done => new MarkConversationReadResult.Marked(),
            ConversationChange.NotFound => new MarkConversationReadResult.NotFound(),
            ConversationChange.NotEligible => new MarkConversationReadResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected MarkConversationRead outcome.")
        };
    }
}
