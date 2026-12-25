using WeCan.Application.Outcomes;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Events.Updates;

/// <summary>What an organizer tells everyone registered. Nobody answers there.</summary>
public interface IEventUpdates
{
    /// <summary>
    /// Writes an update and tells everyone registered. The same <paramref name="clientId"/> gives the first one back.
    /// </summary>
    Task<Outcome<Guid>> SendAsync(Guid userId, Guid eventId, Guid clientId, string text, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>The updates, the newest first, for the organizer and registered people.</summary>
    Task<Outcome<Page<EventUpdate>>> ListAsync(Guid userId, Guid eventId, PageRequest page,
        CancellationToken cancellationToken);
}

/// <summary>One update.</summary>
/// <param name="Id">The update.</param>
/// <param name="Text">What it says.</param>
/// <param name="SentAt">When it was written, in UTC.</param>
public sealed record EventUpdate(Guid Id, string Text, DateTimeOffset SentAt);
