using WeCan.Application.Outcomes;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Events.Registrations;

/// <summary>Who comes to an event. The organizer reads names and never contact details.</summary>
public interface IEventRegistrations
{
    /// <summary>Takes a seat. Repeating it takes no second one.</summary>
    Task<Refusal?> RegisterAsync(Guid userId, Guid eventId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Gives the seat back. Repeating it changes nothing.</summary>
    Task<Refusal?> UnregisterAsync(Guid userId, Guid eventId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Takes a person's seat away, by the organizer. The person cannot register again.</summary>
    Task<Refusal?> RemoveAsync(Guid userId, Guid eventId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>The registered people, the newest first, for the organizer only.</summary>
    Task<Outcome<Page<EventRegistration>>> ListAsync(Guid userId, Guid eventId, PageRequest page,
        CancellationToken cancellationToken);
}

/// <summary>A person who has a seat, as the organizer sees them.</summary>
/// <param name="UserId">The person, to report or block them.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="RegisteredAt">Since when they have the seat, in UTC.</param>
public sealed record EventRegistration(Guid UserId, string DisplayName, DateTimeOffset RegisteredAt);
