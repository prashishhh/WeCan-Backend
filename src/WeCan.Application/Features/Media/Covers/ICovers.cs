using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.Covers;

/// <summary>The covers of events and communities.</summary>
/// <remarks>
/// The organizer changes the cover of an event, the owner and the admins that of a community. Every change locks the event
/// or community, so it and the end of either take turns.
/// </remarks>
public interface ICovers
{
    /// <summary>
    /// Why the caller could not change the cover now, or null. Saves the work on a file that would be refused anyway.
    /// </summary>
    Task<Refusal?> CanChangeAsync(Guid userId, CoverSubject subject, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Adds a stored picture as the new cover, which then waits for its check. The approved one stays until then. An
    /// earlier one that waited or was refused goes at once.
    /// </summary>
    Task<Refusal?> AddAsync(Guid userId, CoverSubject subject, string storageKey, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Takes every cover away, also one that waits. Repeating it changes nothing.</summary>
    Task<Refusal?> RemoveAsync(Guid userId, CoverSubject subject, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>What a cover belongs to.</summary>
/// <param name="Purpose">Says whether it is an event or a community.</param>
/// <param name="Id">The event or community.</param>
public sealed record CoverSubject(PhotoPurpose Purpose, Guid Id);
