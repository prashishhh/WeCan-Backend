using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.GetOwnNow;

/// <summary>Reads the caller's own open session, and their last choices for the form.</summary>
public sealed class GetOwnNowHandler(ICurrentCaller caller, IFeatureSwitches switches, INowSessions sessions,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<GetOwnNowResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new GetOwnNowResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new GetOwnNowResult.NotFound();
        }

        return await sessions.ReadOwnAsync(account.UserId, clock.GetUtcNow(), cancellationToken) is { } own
            ? new GetOwnNowResult.Found(own)
            : new GetOwnNowResult.NotEligible();
    }
}
