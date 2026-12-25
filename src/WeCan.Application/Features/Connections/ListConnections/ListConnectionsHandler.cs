using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Connections.ListConnections;

/// <summary>Lists the people the caller is connected with.</summary>
public sealed class ListConnectionsHandler(ICurrentCaller caller, IConnections connections)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListConnectionsResult> HandleAsync(string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListConnectionsResult.Forbidden();
        }

        if (PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new ListConnectionsResult.Invalid();
        }

        var page = await connections.ListAsync(account.UserId, request, cancellationToken);
        return page is null ? new ListConnectionsResult.NotEligible() : new ListConnectionsResult.Found(page);
    }
}
