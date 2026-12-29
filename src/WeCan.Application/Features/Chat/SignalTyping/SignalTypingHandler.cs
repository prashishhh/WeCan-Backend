using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Login.CheckSession;

namespace WeCan.Application.Features.Chat.SignalTyping;

/// <summary>Tells the other people in a chat that somebody is typing. Nothing is stored.</summary>
/// <remarks>
/// It runs on the live connection, which outlives a single request. So the device session is checked again each time, as
/// it is before every signal in the other direction. The caller never learns whether anybody was told.
/// </remarks>
public sealed class SignalTypingHandler(CheckSessionHandler checkSessionHandler, IConversations conversations,
    TimeProvider clock)
{
    /// <summary>Runs the operation. Returns false when the sign-in on this device has ended.</summary>
    /// <param name="sessionId">The device session of the live connection.</param>
    /// <param name="userId">The account of the live connection.</param>
    /// <param name="conversationId">The chat in which the person types.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<bool> HandleAsync(Guid sessionId, Guid userId, Guid conversationId,
        CancellationToken cancellationToken)
    {
        if (!await checkSessionHandler.HandleAsync(sessionId, userId, cancellationToken))
        {
            return false;
        }

        await conversations.SignalTypingAsync(userId, conversationId, clock.GetUtcNow(), cancellationToken);
        return true;
    }
}
