using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Features.Plans;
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
    HomeSections sections, TimeProvider clock)
{
    /// <summary>How many cards a list has.</summary>
    public const int Shown = 6;

    private static readonly PageRequest FirstFew = new(After: null, Shown);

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
        var area = areaCode ?? state.Area?.Code;
        var now = clock.GetUtcNow();
        var plans = PlanFilter.TryCreate(areaCode: area)!;

        var unread = notifications.ListAsync(userId, new PageRequest(After: null, Limit: 1), cancellationToken);
        var own = on.Contains(DiscoveryFeature.Now)
            ? sessions.ReadOwnAsync(userId, now, cancellationToken)
            : Task.FromResult<OwnNow?>(null);
        var fitting = PeopleAsync(userId, on.Contains(DiscoveryFeature.People), now, cancellationToken);
        var activities = ReadAsync(DiscoveryFeature.Activities,
            () => sections.Activities.BrowseAsync(userId, plans, FirstFew, now, cancellationToken));
        var events = ReadAsync(DiscoveryFeature.Events,
            () => sections.Events.BrowseAsync(userId, plans, FirstFew, now, cancellationToken));
        var communities = ReadAsync(DiscoveryFeature.Communities, () => sections.Communities.BrowseAsync(userId,
            CommunityFilter.TryCreate(areaCode: area)! with { OrWithoutArea = true }, FirstFew, cancellationToken));
        var places = ReadAsync(DiscoveryFeature.Places, () => sections.Places.BrowseAsync(userId,
            PlaceFilter.TryCreate(areaCode: area)!, FirstFew, cancellationToken));
        var opportunities = ReadAsync(DiscoveryFeature.Opportunities, () => sections.Opportunities.BrowseAsync(userId,
            OpportunityFilter.TryCreate(areaCode: area)! with { OrWithoutArea = true }, FirstFew, now,
            cancellationToken));
        await Task.WhenAll(unread, own, fitting, activities, events, communities, places, opportunities);

        return new Outcome<DiscoveryHome>.Done(new DiscoveryHome(state.Area, DiscoveryProfileView.From(state).Missing,
            (await unread)?.Unread ?? 0, (await own)?.Session, await fitting, await activities, await events,
            await communities, await places, await opportunities));

        // An account that lost its access a moment ago gets no cards. Its next request is refused.
        async Task<IReadOnlyList<T>?> ReadAsync<T>(DiscoveryFeature feature, Func<Task<Outcome<Page<T>>>> browse) =>
            on.Contains(feature) && await browse() is Outcome<Page<T>>.Done found ? found.Value.Items : null;
    }

    private async Task<IReadOnlyList<PersonCard>?> PeopleAsync(Guid userId, bool isOn, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        isOn && await people.BrowseAsync(userId, PeopleFilter.TryCreate()!, new RankedRequest(Skip: 0, Shown), now,
            cancellationToken) is PeopleReading.Found found ? found.Page.Items : null;
}
