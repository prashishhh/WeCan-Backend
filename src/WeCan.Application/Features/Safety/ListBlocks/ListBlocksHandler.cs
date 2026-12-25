using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Safety.ListBlocks;

/// <summary>Lists the people the caller blocked, so that they can be unblocked. It never shows who blocked the caller.</summary>
public sealed class ListBlocksHandler(ICurrentCaller caller, IBlocks blocks)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListBlocksResult> HandleAsync(string? cursor, int? limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListBlocksResult.Forbidden();
        }

        if (PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new ListBlocksResult.Invalid();
        }

        return await blocks.ListAsync(account.UserId, request, cancellationToken) is { } page
            ? new ListBlocksResult.Found(page)
            : new ListBlocksResult.NotEligible();
    }
}
