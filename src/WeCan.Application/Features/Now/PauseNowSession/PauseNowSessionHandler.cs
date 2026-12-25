using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.PauseNowSession;

/// <summary>Hides the caller's session for now. Its end time does not move.</summary>
public sealed class PauseNowSessionHandler(ICurrentCaller caller, IFeatureSwitches switches, INowSessions sessions,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<PauseNowSessionResult> HandleAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new PauseNowSessionResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new PauseNowSessionResult.NotFound();
        }

        return await sessions.ChangeAsync(account.UserId, sessionId, NowAction.Pause, clock.GetUtcNow(),
            cancellationToken) switch
        {
            NowChange.Done => new PauseNowSessionResult.Paused(),
            NowChange.Ended => new PauseNowSessionResult.Ended(),
            NowChange.Matched => new PauseNowSessionResult.Matched(),
            NowChange.NotFound => new PauseNowSessionResult.NotFound(),
            NowChange.NotEligible => new PauseNowSessionResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };
    }
}
