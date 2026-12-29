using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.GetPerson;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.People.FindPersonByUsername;

/// <summary>Opens the profile of the person with one exact username (decision C44).</summary>
/// <remarks>
/// Shared goals and interests do not matter, because whoever types a whole username knows whom they look for.
/// Everything that protects the other person does: whether they chose to appear, blocks, the state of both accounts and
/// the limit on profiles. There is no list, no part of a name and no hint that a name exists.
/// </remarks>
public sealed class FindPersonByUsernameHandler(ICurrentCaller caller, IFeatureSwitches switches, IVisiblePeople people,
    IConnections connections, ISharedRateLimits limits, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller. The answers are those of opening a profile.</summary>
    /// <param name="input">The whole username. Capitals do not matter.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<GetPersonResult> HandleAsync(string? input, CancellationToken cancellationToken)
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

        if (await limits.TryAcquireAsync(ProfileViews.Limit, account.UserId.ToString("D"), cancellationToken)
            is { } retryAfter)
        {
            return new GetPersonResult.LimitReached(retryAfter);
        }

        // Something that can be nobody's username gets the answer of a name that nobody has.
        if (Username.TryCreate(input) is not { } username)
        {
            return new GetPersonResult.NotFound();
        }

        var now = clock.GetUtcNow();
        return await people.OpenAsync(account.UserId, username, now, cancellationToken) switch
        {
            PersonReading.Found found =>
                await connections.WithRequestAsync(account.UserId, found.Person, now, cancellationToken),
            PersonReading.NotFound => new GetPersonResult.NotFound(),
            PersonReading.Incomplete incomplete =>
                new GetPersonResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            PersonReading.NotEligible => new GetPersonResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected profile outcome.")
        };
    }
}
