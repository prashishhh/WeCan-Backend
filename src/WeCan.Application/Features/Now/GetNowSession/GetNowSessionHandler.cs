using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.GetNowSession;

/// <summary>Opens one session of somebody who is free right now.</summary>
public sealed class GetNowSessionHandler(ICurrentCaller caller, IFeatureSwitches switches, INowSessions sessions,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<GetNowSessionResult> HandleAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new GetNowSessionResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new GetNowSessionResult.NotFound();
        }

        return await sessions.OpenAsync(account.UserId, sessionId, clock.GetUtcNow(), cancellationToken) switch
        {
            NowOpening.Found found => new GetNowSessionResult.Found(found.Card),
            NowOpening.Incomplete incomplete =>
                new GetNowSessionResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            NowOpening.NotFound => new GetNowSessionResult.NotFound(),
            NowOpening.NotEligible => new GetNowSessionResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected session outcome.")
        };
    }
}
