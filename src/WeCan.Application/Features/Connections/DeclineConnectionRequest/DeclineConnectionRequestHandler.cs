using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Connections.DeclineConnectionRequest;

/// <summary>Declines a request the caller received. The sender is not told, and sees only that it no longer waits.</summary>
public sealed class DeclineConnectionRequestHandler(ICurrentCaller caller, IConnections connections, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<DeclineConnectionRequestResult> HandleAsync(Guid requestId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new DeclineConnectionRequestResult.Forbidden();
        }

        return (await connections.CloseAsync(account.UserId, requestId, RequestAction.Decline, clock.GetUtcNow(),
            cancellationToken)).Outcome switch
        {
            RequestClosing.Done => new DeclineConnectionRequestResult.Declined(),
            RequestClosing.Closed => new DeclineConnectionRequestResult.Closed(),
            RequestClosing.NotFound => new DeclineConnectionRequestResult.NotFound(),
            RequestClosing.NotEligible => new DeclineConnectionRequestResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };
    }
}
