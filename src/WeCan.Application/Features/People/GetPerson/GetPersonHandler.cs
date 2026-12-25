using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.People.GetPerson;

/// <summary>Opens the profile of a person who chose to appear.</summary>
public sealed class GetPersonHandler(ICurrentCaller caller, IFeatureSwitches switches, IVisiblePeople people,
    ISharedRateLimits limits, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="otherId">The person to open.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<GetPersonResult> HandleAsync(Guid otherId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new GetPersonResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.People))
        {
            return new GetPersonResult.NotFound();
        }

        // Guesses count as well, so the limit does not tell which identifiers exist.
        if (await limits.TryAcquireAsync(ProfileViews.Limit, account.UserId.ToString("D"), cancellationToken) is { } retryAfter)
        {
            return new GetPersonResult.LimitReached(retryAfter);
        }

        return await people.OpenAsync(account.UserId, otherId, clock.GetUtcNow(), cancellationToken) switch
        {
            PersonReading.Found found => new GetPersonResult.Found(found.Person),
            PersonReading.NotFound => new GetPersonResult.NotFound(),
            PersonReading.Incomplete incomplete =>
                new GetPersonResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            PersonReading.NotEligible => new GetPersonResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected profile outcome.")
        };
    }
}
