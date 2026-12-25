using WeCan.Application.Features.Discovery.Cards;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Discovery.GetDiscoveryHome;

/// <summary>Reads the first screen of Discovery: the first few of each list, as that list itself would show them.</summary>
/// <remarks>
/// Every part comes from the feature that owns it, which applies its own access rules. The parts are read side by side.
/// Nothing is widened when an area has little to show, because the person does that themselves in the list.
/// </remarks>
public sealed class GetDiscoveryHomeHandler(ICurrentCaller caller, IFeatureSwitches switches,
    IDiscoveryProfiles profiles, INotifications notifications, INowSessions sessions, IVisiblePeople people,
    DiscoveryCardsReader cards, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="areaCode">Another city or municipality to look at, or null for the saved one.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<DiscoveryHome>> HandleAsync(string? areaCode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account { UserId: var userId })
        {
            return new Outcome<DiscoveryHome>.Refused(new Refusal.Forbidden());
        }

        if (areaCode is not null && !DiscoveryProfileRules.IsChoiceCode(areaCode))
        {
            return new Outcome<DiscoveryHome>.Refused(new Refusal.Invalid());
        }

        if (await profiles.ReadAsync(userId, cancellationToken) is not { } state)
        {
            return new Outcome<DiscoveryHome>.Refused(new Refusal.NotEligible());
        }

        var on = await switches.OnAsync(cancellationToken);
        var now = clock.GetUtcNow();

        var unread = notifications.ListAsync(userId, new PageRequest(After: null, Limit: 1), cancellationToken);
        var own = on.Contains(DiscoveryFeature.Now)
            ? sessions.ReadOwnAsync(userId, now, cancellationToken)
            : Task.FromResult<OwnNow?>(null);
        var fitting = PeopleAsync(userId, on.Contains(DiscoveryFeature.People), now, cancellationToken);
        var lists = cards.ReadAsync(userId, on, areaCode ?? state.Area?.Code, text: null, now, cancellationToken);
        await Task.WhenAll(unread, own, fitting, lists);

        return new Outcome<DiscoveryHome>.Done(new DiscoveryHome(state.Area, DiscoveryProfileView.From(state).Missing,
            (await unread)?.Unread ?? 0, (await own)?.Session, await fitting, await lists));
    }

    private async Task<IReadOnlyList<PersonCard>?> PeopleAsync(Guid userId, bool isOn, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        isOn && await people.BrowseAsync(userId, PeopleFilter.TryCreate()!,
            new RankedRequest(Skip: 0, DiscoveryCardsReader.Shown), now, cancellationToken) is PeopleReading.Found found ? found.Page.Items : null;
}
