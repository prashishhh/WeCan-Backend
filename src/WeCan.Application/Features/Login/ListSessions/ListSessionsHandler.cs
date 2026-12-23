using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Login.ListSessions;

/// <summary>Lists the devices signed in to the caller's own account.</summary>
/// <remarks>
/// Only a WeCan access token names a device session; a caller without one, or whose account is no longer active, is
/// refused. The list holds the device kind and times only, never network addresses or token material.
/// </remarks>
public sealed class ListSessionsHandler(ICurrentCaller caller, IDeviceSessions sessions, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<ListSessionsResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListSessionsResult.Forbidden();
        }

        var live = await sessions.ListAsync(account.UserId, clock.GetUtcNow(), cancellationToken);
        return live is null
            ? new ListSessionsResult.Forbidden()
            : new ListSessionsResult.Found(live, account.SessionId);
    }
}
