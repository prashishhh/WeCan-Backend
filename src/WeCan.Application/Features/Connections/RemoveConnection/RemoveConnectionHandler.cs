using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Connections.RemoveConnection;

/// <summary>Ends a connection. Either person can, at any time, and the other is not told.</summary>
public sealed class RemoveConnectionHandler(ICurrentCaller caller, IConnections connections, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<RemoveConnectionResult> HandleAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new RemoveConnectionResult.Forbidden();
        }

        return await connections.RemoveAsync(account.UserId, connectionId, clock.GetUtcNow(), cancellationToken) switch
        {
            RequestClosing.Done => new RemoveConnectionResult.Removed(),
            RequestClosing.NotFound => new RemoveConnectionResult.NotFound(),
            RequestClosing.NotEligible => new RemoveConnectionResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected removal outcome.")
        };
    }
}
