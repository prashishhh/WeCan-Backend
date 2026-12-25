using WeCan.Application.Features.Events.Events;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Events.BrowseEvents;

/// <summary>One page of events.</summary>
/// <param name="Items">The soonest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record EventListResponse(IReadOnlyList<EventCardResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static EventListResponse From(Page<EventCard> page) =>
        new([.. page.Items.Select(EventCardResponse.From)], page.Next?.Encode());
}
