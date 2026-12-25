using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Connections.AcceptConnectionRequest;

/// <summary>Accepts a request the caller received, which connects the two people and opens their chat. The sender is told.</summary>
public sealed class AcceptConnectionRequestHandler(ICurrentCaller caller, IConnections connections, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<AcceptConnectionRequestResult> HandleAsync(Guid requestId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new AcceptConnectionRequestResult.Forbidden();
        }

        return await connections.CloseAsync(account.UserId, requestId, RequestAction.Accept, clock.GetUtcNow(),
            cancellationToken) switch
        {
            { Outcome: RequestClosing.Done, ConversationId: { } chat } =>
                new AcceptConnectionRequestResult.Accepted(chat),
            { Outcome: RequestClosing.Closed } => new AcceptConnectionRequestResult.Closed(),
            { Outcome: RequestClosing.NotFound } => new AcceptConnectionRequestResult.NotFound(),
            { Outcome: RequestClosing.NotEligible } => new AcceptConnectionRequestResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };
    }
}
