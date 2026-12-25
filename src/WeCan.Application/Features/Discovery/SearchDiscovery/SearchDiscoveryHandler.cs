using WeCan.Application.Features.Discovery.Cards;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Discovery.SearchDiscovery;

/// <summary>Searches activities, events, communities, places and opportunities at once.</summary>
/// <remarks>
/// It finds only what the caller could also reach by paging through the lists. People are not part of it, so nobody can be
/// looked up by name. The search itself is neither kept nor logged.
/// </remarks>
public sealed class SearchDiscoveryHandler(ICurrentCaller caller, IDiscoveryAccess access, IFeatureSwitches switches,
    DiscoveryCardsReader cards, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="text">What the person typed.</param>
    /// <param name="areaCode">The city or municipality to stay in, or null for all of Nepal.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<DiscoveryCards>> HandleAsync(string? text, string? areaCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account { UserId: var userId })
        {
            return new Outcome<DiscoveryCards>.Refused(new Refusal.Forbidden());
        }

        if (SearchText.TryCreate(text) is null
            || areaCode is not null && !DiscoveryProfileRules.IsChoiceCode(areaCode))
        {
            return new Outcome<DiscoveryCards>.Refused(new Refusal.Invalid());
        }

        if (!await access.IsAllowedAsync(userId, cancellationToken))
        {
            return new Outcome<DiscoveryCards>.Refused(new Refusal.NotEligible());
        }

        return new Outcome<DiscoveryCards>.Done(await cards.ReadAsync(userId,
            await switches.OnAsync(cancellationToken), areaCode, text, clock.GetUtcNow(), cancellationToken));
    }
}
