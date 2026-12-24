using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Chat;

namespace WeCan.Application.Features.Chat.SendMessage;

/// <summary>Writes a message in one of the caller's chats.</summary>
public sealed class SendMessageHandler(ICurrentCaller caller, IConversations conversations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="conversationId">The chat.</param>
    /// <param name="clientMessageId">The identifier the app gave the message, the same for every attempt.</param>
    /// <param name="input">What the person wrote.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<SendMessageResult> HandleAsync(Guid conversationId, Guid clientMessageId, string? input,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SendMessageResult.Forbidden();
        }

        if (clientMessageId == Guid.Empty || MessageText.TryCreate(input) is not { } text)
        {
            return new SendMessageResult.Invalid();
        }

        return await conversations.SendAsync(account.UserId, conversationId, clientMessageId, text, clock.GetUtcNow(),
            cancellationToken) switch
        {
            MessageSending.Sent sent => new SendMessageResult.Sent(sent.Message),
            MessageSending.Closed => new SendMessageResult.Closed(),
            MessageSending.LimitReached limit => new SendMessageResult.LimitReached(limit.RetryAfter),
            MessageSending.NotFound => new SendMessageResult.NotFound(),
            MessageSending.NotEligible => new SendMessageResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected SendMessage outcome.")
        };
    }
}
