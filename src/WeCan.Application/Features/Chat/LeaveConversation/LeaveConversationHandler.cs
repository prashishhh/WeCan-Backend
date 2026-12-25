using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Chat.LeaveConversation;

/// <summary>Takes the caller out of a chat, which closes a private one for both.</summary>
public sealed class LeaveConversationHandler(ICurrentCaller caller, IConversations conversations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="conversationId">The chat.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<LeaveConversationResult> HandleAsync(Guid conversationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new LeaveConversationResult.Forbidden();
        }

        return await conversations.LeaveAsync(account.UserId, conversationId, clock.GetUtcNow(), cancellationToken) switch
        {
            ConversationChange.Done => new LeaveConversationResult.Left(),
            ConversationChange.NotFound => new LeaveConversationResult.NotFound(),
            ConversationChange.ActivityOpen => new LeaveConversationResult.ActivityOpen(),
            ConversationChange.NotEligible => new LeaveConversationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected LeaveConversation outcome.")
        };
    }
}
