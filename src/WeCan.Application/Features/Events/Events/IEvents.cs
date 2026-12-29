using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Events;

namespace WeCan.Application.Features.Events.Events;

/// <summary>Events, as their organizers plan them and as others find them.</summary>
/// <remarks>
/// A viewer who may not see an event gets <see cref="Refusal.NotFound"/>, whatever the reason. Every change locks the
/// event, so seats, changes, the check by staff and a cancellation take turns.
/// </remarks>
public interface IEvents
{
    /// <summary>
    /// Saves a draft that only its organizer sees. The same <paramref name="clientId"/> of the same person gives the first one
    /// back and saves nothing.
    /// </summary>
    Task<Outcome<Guid>> CreateAsync(Guid userId, EventPlan plan, Guid? clientId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>How many events the person can still create now, and whether staff check the next one.</summary>
    Task<Outcome<EventAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Replaces what an event says before it starts. For a published one, the text, the link and another venue wait for
    /// staff (decision C47) and replace a change that waited. Registered people are told what applies at once.
    /// </summary>
    Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid eventId, EventPlan plan, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Shows a draft to others, or sends it to staff when it is the organizer's first (decision C17). Answers which of the
    /// two happened. Repeating it changes nothing.
    /// </summary>
    Task<Outcome<EventState>> PublishAsync(Guid userId, Guid eventId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Calls an event off and tells everyone registered. Repeating it changes nothing.</summary>
    Task<Refusal?> CancelAsync(Guid userId, Guid eventId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One event that the viewer may see.</summary>
    Task<Outcome<EventDetails>> GetAsync(Guid userId, Guid eventId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Coming public events, or those of one community, the soonest first.</summary>
    Task<Outcome<Page<EventCard>>> BrowseAsync(Guid userId, PlanFilter filter, PageRequest page, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Those of the given events that the viewer may see. The others are left out.</summary>
    Task<IReadOnlyList<EventCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> eventIds, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes cancelled drafts, and registrations that were given back, some time after the event closed. Returns their
    /// number.
    /// </summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
