using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Chat.DeleteMessage;

/// <summary>Deletes the text of one of the caller's own messages for everyone. The message keeps its place.</summary>
public sealed class DeleteMessageHandler(ICurrentCaller caller, IConversations conversations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="conversationId">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<DeleteMessageResult> HandleAsync(Guid conversationId, Guid messageId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new DeleteMessageResult.Forbidden();
        }

        return await conversations.DeleteMessageAsync(account.UserId, conversationId, messageId, clock.GetUtcNow(),
            cancellationToken) switch
        {
            ConversationChange.Done => new DeleteMessageResult.Deleted(),
            ConversationChange.NotFound => new DeleteMessageResult.NotFound(),
            ConversationChange.NotEligible => new DeleteMessageResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected DeleteMessage outcome.")
        };
    }
}
