using WeCan.Api.Features.Media;
using WeCan.Application.Features.Events.Events;

namespace WeCan.Api.Features.Events.GetEvent;

/// <summary>An event as the caller may see it.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="Venue">Where it takes place. Null for one that is only online.</param>
/// <param name="PlaceId">
/// The page of the place, when the organizer chose one from the list. Null when it is not listed any more.
/// </param>
/// <param name="OnlineLink">The link, for the organizer and registered people, otherwise null.</param>
/// <param name="Refusal">What staff wrote when they refused it or its last change, for its organizer, otherwise null.</param>
/// <param name="Change">A change that waits for staff, for the organizer, otherwise null.</param>
/// <param name="NewCover">A cover that waits for staff or was refused, for the organizer, otherwise null.</param>
/// <param name="Saved">Whether the caller saved it.</param>
public sealed record EventResponse(EventCardResponse Card, string Description, string? Venue, Guid? PlaceId,
    string? OnlineLink, string? Refusal, EventChangeResponse? Change, NewCoverResponse? NewCover, bool Saved)
{
    /// <summary>Maps the application's event to the contract.</summary>
    internal static EventResponse From(EventDetails details) => new(EventCardResponse.From(details.Card),
        details.Description, details.Venue, details.PlaceId, details.OnlineLink, details.Refusal,
        EventChangeResponse.From(details.Change), NewCoverResponse.From(details.NewCover), details.IsSaved);
}
