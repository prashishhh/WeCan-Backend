using WeCan.Application.Features.Events.Events;

namespace WeCan.Api.Features.Events.GetEvent;

/// <summary>An event as the caller may see it.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="Venue">Where it takes place. Null for one that is only online.</param>
/// <param name="OnlineLink">The link, for the organizer and registered people, otherwise null.</param>
/// <param name="Refusal">What staff wrote when they refused it, for its organizer, otherwise null.</param>
public sealed record EventResponse(EventCardResponse Card, string Description, string? Venue, string? OnlineLink,
    string? Refusal)
{
    /// <summary>Maps the application's event to the contract.</summary>
    internal static EventResponse From(EventDetails details) => new(EventCardResponse.From(details.Card),
        details.Description, details.Venue, details.OnlineLink, details.Refusal);
}
