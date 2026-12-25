using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;

namespace WeCan.Application.Features.People.BrowsePeople;

/// <summary>Lists people who chose to appear, those who fit the caller best first.</summary>
public sealed class BrowsePeopleHandler(ICurrentCaller caller, IFeatureSwitches switches, IVisiblePeople people,
    ISharedRateLimits limits, TimeProvider clock)
{
    private static readonly SharedLimit Pages =
        new("people-pages", PeopleRules.PagesPerWindow, PeopleRules.ProfileWindow);

    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The filter and the page, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<BrowsePeopleResult> HandleAsync(BrowsePeopleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new BrowsePeopleResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.People))
        {
            return new BrowsePeopleResult.NotFound();
        }

        if (PeopleFilter.TryCreate(command.Intents, command.Interests, command.AreaCode, command.MinAge,
                command.MaxAge, command.Languages) is not { } filter
            || RankedRequest.TryCreate(command.Cursor, command.Limit) is not { } request)
        {
            return new BrowsePeopleResult.Invalid();
        }

        if (await limits.TryAcquireAsync(Pages, account.UserId.ToString("D"), cancellationToken) is { } retryAfter)
        {
            return new BrowsePeopleResult.LimitReached(retryAfter);
        }

        return await people.BrowseAsync(account.UserId, filter, request, clock.GetUtcNow(), cancellationToken) switch
        {
            PeopleReading.Found found => new BrowsePeopleResult.Found(found.Page),
            PeopleReading.Incomplete incomplete =>
                new BrowsePeopleResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            PeopleReading.NotEligible => new BrowsePeopleResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected people list outcome.")
        };
    }
}
