using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Moderation.Places;

/// <summary>
/// The work of the team on places, on the moderation role. It sees every place, also those that people do not. What
/// OpenStreetMap says is never changed: a correction is kept beside it and stays when the source is read again.
/// </summary>
public interface IPlaceDesk
{
    /// <summary>One page of places, by name.</summary>
    Task<Page<StaffPlaceCard>> ListAsync(StaffPlaceFilter filter, PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>One place with what its source says and the open reports, or null when there is none.</summary>
    Task<StaffPlace?> FindAsync(Guid placeId, CancellationToken cancellationToken);

    /// <summary>Adds a place of the team. The area follows from the position.</summary>
    /// <param name="placeId">Its new identifier.</param>
    /// <param name="content">What it says.</param>
    /// <param name="isListed">Whether people see it at once. Otherwise it is a draft.</param>
    /// <param name="decision">Who adds it.</param>
    /// <param name="cancellationToken">Cancels before it is saved.</param>
    Task<DecisionOutcome> AddAsync(Guid placeId, PlaceContent content, bool isListed, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>
    /// Saves what a place should say, and answers its reports. For an entry of OpenStreetMap, only the values that differ
    /// from the source are kept as a correction.
    /// </summary>
    Task<DecisionOutcome> CorrectAsync(Guid placeId, PlaceContent content, int seenReports, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Shows a place to everybody. Listing a listed one changes nothing.</summary>
    Task<DecisionOutcome> ListPlaceAsync(Guid placeId, StaffDecision decision, CancellationToken cancellationToken);

    /// <summary>Takes a place off the list for good, and answers its reports.</summary>
    Task<DecisionOutcome> HideAsync(Guid placeId, int seenReports, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Notes that a place is right as it is, and answers its reports.</summary>
    Task<DecisionOutcome> CheckAsync(Guid placeId, int seenReports, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Gives a place this stored picture as its cover. The one it had goes at once.</summary>
    /// <param name="placeId">The place, whatever its state.</param>
    /// <param name="storageKey">The key of the stored files.</param>
    /// <param name="source">Where the picture comes from.</param>
    /// <param name="decision">Who adds it.</param>
    /// <param name="cancellationToken">Cancels before it is saved.</param>
    Task<DecisionOutcome> SetCoverAsync(Guid placeId, string storageKey, PlacePhotoSource source,
        StaffDecision decision, CancellationToken cancellationToken);

    /// <summary>Takes the cover of a place away. Repeating it changes nothing.</summary>
    Task<DecisionOutcome> RemoveCoverAsync(Guid placeId, StaffDecision decision, CancellationToken cancellationToken);
}
