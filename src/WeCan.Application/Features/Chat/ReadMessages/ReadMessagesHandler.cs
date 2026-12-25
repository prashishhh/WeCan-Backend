using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Chat.ReadMessages;

/// <summary>Reads messages: the newest, older ones, or what the app missed while it was offline.</summary>
public sealed class ReadMessagesHandler(ICurrentCaller caller, IConversations conversations)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="conversationId">The chat.</param>
    /// <param name="before">Reads the messages just before this place, or null.</param>
    /// <param name="after">Reads the messages just after this place, or null.</param>
    /// <param name="limit">The most messages, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ReadMessagesResult> HandleAsync(Guid conversationId, long? before, long? after, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ReadMessagesResult.Forbidden();
        }

        if (MessageRange.TryCreate(before, after, limit) is not { } range)
        {
            return new ReadMessagesResult.Invalid();
        }

        return await conversations.ReadAsync(account.UserId, conversationId, range, cancellationToken) switch
        {
            MessageReading.Found found => new ReadMessagesResult.Found(found.Page),
            MessageReading.NotFound => new ReadMessagesResult.NotFound(),
            MessageReading.NotEligible => new ReadMessagesResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected ReadMessages outcome.")
        };
    }
}
