using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.EndNowSession;

/// <summary>Ends the caller's session before its time.</summary>
public sealed class EndNowSessionHandler(ICurrentCaller caller, IFeatureSwitches switches, INowSessions sessions,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<EndNowSessionResult> HandleAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new EndNowSessionResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new EndNowSessionResult.NotFound();
        }

        return await sessions.ChangeAsync(account.UserId, sessionId, NowAction.End, clock.GetUtcNow(),
            cancellationToken) switch
        {
            NowChange.Done => new EndNowSessionResult.Closed(),
            NowChange.NotFound => new EndNowSessionResult.NotFound(),
            NowChange.NotEligible => new EndNowSessionResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };
    }
}
