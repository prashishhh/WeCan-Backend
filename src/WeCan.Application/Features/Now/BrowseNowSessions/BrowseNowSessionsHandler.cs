using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.BrowseNowSessions;

/// <summary>Lists who is free right now, the newest session first.</summary>
public sealed class BrowseNowSessionsHandler(ICurrentCaller caller, IFeatureSwitches switches, INowSessions sessions,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<BrowseNowSessionsResult> HandleAsync(string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new BrowseNowSessionsResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new BrowseNowSessionsResult.NotFound();
        }

        if (PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new BrowseNowSessionsResult.Invalid();
        }

        return await sessions.BrowseAsync(account.UserId, request, clock.GetUtcNow(), cancellationToken) switch
        {
            NowReading.Found found => new BrowseNowSessionsResult.Found(found.Page),
            NowReading.Incomplete incomplete =>
                new BrowseNowSessionsResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            NowReading.NotEligible => new BrowseNowSessionsResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected session list outcome.")
        };
    }
}
