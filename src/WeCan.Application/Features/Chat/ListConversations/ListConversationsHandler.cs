using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Chat.ListConversations;

/// <summary>Lists the chats the caller is in.</summary>
public sealed class ListConversationsHandler(ICurrentCaller caller, IConversations conversations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ListConversationsResult> HandleAsync(string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListConversationsResult.Forbidden();
        }

        if (PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new ListConversationsResult.Invalid();
        }

        var page = await conversations.ListAsync(account.UserId, request, clock.GetUtcNow(), cancellationToken);
        return page is null ? new ListConversationsResult.NotEligible() : new ListConversationsResult.Found(page);
    }
}
