using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.ResumeNowSession;

/// <summary>Shows the caller's session again, after a pause or after a match that fell through (decision C15).</summary>
public sealed class ResumeNowSessionHandler(ICurrentCaller caller, IFeatureSwitches switches, INowSessions sessions,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ResumeNowSessionResult> HandleAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ResumeNowSessionResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new ResumeNowSessionResult.NotFound();
        }

        return await sessions.ChangeAsync(account.UserId, sessionId, NowAction.Resume, clock.GetUtcNow(),
            cancellationToken) switch
        {
            NowChange.Done => new ResumeNowSessionResult.Shown(),
            NowChange.Ended => new ResumeNowSessionResult.Ended(),
            NowChange.NotFound => new ResumeNowSessionResult.NotFound(),
            NowChange.NotEligible => new ResumeNowSessionResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };
    }
}
