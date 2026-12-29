using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Chat.MuteConversation;

/// <summary>Turns the phone alerts of one chat off or on for the caller. Nobody else is told.</summary>
public sealed class MuteConversationHandler(ICurrentCaller caller, IConversations conversations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="conversationId">The chat.</param>
    /// <param name="isMuted">Whether the phone stays silent about this chat.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<MuteConversationResult> HandleAsync(Guid conversationId, bool isMuted,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new MuteConversationResult.Forbidden();
        }

        return await conversations.SetMutedAsync(account.UserId, conversationId, isMuted, clock.GetUtcNow(),
            cancellationToken) switch
        {
            ConversationChange.Done => new MuteConversationResult.Saved(),
            ConversationChange.NotFound => new MuteConversationResult.NotFound(),
            ConversationChange.NotEligible => new MuteConversationResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected MuteConversation outcome.")
        };
    }
}
