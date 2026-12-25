using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Chat.GetConversation;

/// <summary>Opens one chat: who it is with, and whether it accepts messages.</summary>
public sealed class GetConversationHandler(ICurrentCaller caller, IConversations conversations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="conversationId">The chat.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<GetConversationResult> HandleAsync(Guid conversationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new GetConversationResult.Forbidden();
        }

        return await conversations.GetAsync(account.UserId, conversationId, clock.GetUtcNow(), cancellationToken) switch
        {
            ConversationReading.Found found => new GetConversationResult.Found(found.Conversation),
            ConversationReading.NotFound => new GetConversationResult.NotFound(),
            ConversationReading.NotEligible => new GetConversationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected GetConversation outcome.")
        };
    }
}
