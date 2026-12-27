using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.BrowsePeople;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;

namespace WeCan.Application.Features.People.BrowsePeopleCards;

/// <summary>The next cards to swipe: the list of People without those the caller already decided about.</summary>
/// <remarks>
/// There is no cursor. A card leaves the list with the choice about it, so the next cards are always the first ones.
/// </remarks>
public sealed class BrowsePeopleCardsHandler(ICurrentCaller caller, IFeatureSwitches switches, IVisiblePeople people,
    ISharedRateLimits limits, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller. The answers are those of browsing people.</summary>
    /// <param name="command">The filter and the number of cards, as the app sent them. A cursor is ignored.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<BrowsePeopleResult> HandleAsync(BrowsePeopleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new BrowsePeopleResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken))
            .IsSupersetOf([DiscoveryFeature.People, DiscoveryFeature.Swiping]))
        {
            return new BrowsePeopleResult.NotFound();
        }

        if (PeopleFilter.TryCreate(command.Intents, command.Interests, command.AreaCode, command.MinAge,
                command.MaxAge, command.Languages) is not { } filter
            || RankedRequest.TryCreate(cursor: null, command.Limit) is not { } request)
        {
            return new BrowsePeopleResult.Invalid();
        }

        if (await limits.TryAcquireAsync(PeoplePages.Limit, account.UserId.ToString("D"), cancellationToken)
            is { } retryAfter)
        {
            return new BrowsePeopleResult.LimitReached(retryAfter);
        }

        return await people.BrowseUndecidedAsync(account.UserId, filter, request, clock.GetUtcNow(), cancellationToken)
            switch
        {
            PeopleReading.Found found => new BrowsePeopleResult.Found(found.Page),
            PeopleReading.Incomplete incomplete =>
                new BrowsePeopleResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            PeopleReading.NotEligible => new BrowsePeopleResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected card list outcome.")
        };
    }
}
