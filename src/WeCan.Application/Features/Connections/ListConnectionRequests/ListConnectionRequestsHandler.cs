using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Connections.ListConnectionRequests;

/// <summary>Lists the requests that wait for the caller's answer, or that the caller sent and nobody answered yet.</summary>
public sealed class ListConnectionRequestsHandler(ICurrentCaller caller, IConnections connections, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="directionCode">received or sent, as the app sent it.</param>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListConnectionRequestsResult> HandleAsync(string? directionCode, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListConnectionRequestsResult.Forbidden();
        }

        RequestDirection? direction = directionCode switch
        {
            "received" => RequestDirection.Received,
            "sent" => RequestDirection.Sent,
            _ => null
        };
        if (direction is null || PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new ListConnectionRequestsResult.Invalid();
        }

        var page = await connections.ListRequestsAsync(account.UserId, direction.Value, request, clock.GetUtcNow(),
            cancellationToken);
        return page is null
            ? new ListConnectionRequestsResult.NotEligible()
            : new ListConnectionRequestsResult.Found(page);
    }
}
