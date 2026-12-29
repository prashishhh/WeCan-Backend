using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Activities.Activities;

/// <summary>Activities, as their hosts plan them and as others find them.</summary>
/// <remarks>
/// A viewer who may not see an activity gets <see cref="Refusal.NotFound"/>, whatever the reason. Every change locks the
/// activity, so seats, changes and a cancellation take turns.
/// </remarks>
public interface IActivities
{
    /// <summary>
    /// Saves a draft that only its host sees. The same <paramref name="clientId"/> of the same person gives the first one
    /// back and saves nothing.
    /// </summary>
    Task<Outcome<Guid>> CreateAsync(Guid userId, ActivityPlan plan, Guid? clientId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>How many activities the person can still create now.</summary>
    Task<Outcome<PlanAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Replaces what an activity says before it starts. Members are told when the time or place changed.</summary>
    Task<Refusal?> UpdateAsync(Guid userId, Guid activityId, ActivityPlan plan, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Shows a draft to others and opens its group chat. Repeating it changes nothing.</summary>
    Task<Refusal?> PublishAsync(Guid userId, Guid activityId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Calls an activity off and tells every member. Repeating it changes nothing.</summary>
    Task<Refusal?> CancelAsync(Guid userId, Guid activityId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One activity that the viewer may see.</summary>
    Task<Outcome<ActivityDetails>> GetAsync(Guid userId, Guid activityId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Coming public activities, the soonest first.</summary>
    Task<Outcome<Page<ActivityCard>>> BrowseAsync(Guid userId, PlanFilter filter, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Those of the given activities that the viewer may see. The others are left out.</summary>
    Task<IReadOnlyList<ActivityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> activityIds, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes cancelled drafts, and requests and invitations that did not become a seat, some time after the activity
    /// closed. Returns their number.
    /// </summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
