using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Connections.CancelConnectionRequest;

/// <summary>Takes back a request the caller sent. It disappears for the other person, with its notification.</summary>
public sealed class CancelConnectionRequestHandler(ICurrentCaller caller, IConnections connections, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<CancelConnectionRequestResult> HandleAsync(Guid requestId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new CancelConnectionRequestResult.Forbidden();
        }

        return (await connections.CloseAsync(account.UserId, requestId, RequestAction.Cancel, clock.GetUtcNow(),
            cancellationToken)).Outcome switch
        {
            RequestClosing.Done => new CancelConnectionRequestResult.Cancelled(),
            RequestClosing.Closed => new CancelConnectionRequestResult.Closed(),
            RequestClosing.NotFound => new CancelConnectionRequestResult.NotFound(),
            RequestClosing.NotEligible => new CancelConnectionRequestResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };
    }
}
