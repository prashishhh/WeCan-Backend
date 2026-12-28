using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;

namespace WeCan.Application.Features.Now.ExtendNowSession;

/// <summary>Makes the caller's running session longer (decision C51).</summary>
public sealed class ExtendNowSessionHandler(ICurrentCaller caller, IFeatureSwitches switches, INowSessions sessions,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="minutes">Its whole length from the start, as the app offers when starting one.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ExtendNowSessionResult> HandleAsync(Guid sessionId, int minutes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ExtendNowSessionResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new ExtendNowSessionResult.NotFound();
        }

        if (!NowRules.Lengths.Contains(minutes))
        {
            return new ExtendNowSessionResult.Invalid();
        }

        return await sessions.ExtendAsync(account.UserId, sessionId, minutes, clock.GetUtcNow(), cancellationToken) switch
        {
            NowExtending.Extended extended => new ExtendNowSessionResult.Extended(extended.EndsAt),
            NowExtending.NotLonger => new ExtendNowSessionResult.NotLonger(),
            NowExtending.Ended => new ExtendNowSessionResult.Ended(),
            NowExtending.NotFound => new ExtendNowSessionResult.NotFound(),
            NowExtending.NotEligible => new ExtendNowSessionResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };
    }
}
