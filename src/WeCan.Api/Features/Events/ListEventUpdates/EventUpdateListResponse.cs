using WeCan.Application.Features.Events.Updates;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Events.ListEventUpdates;

/// <summary>One page of updates.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record EventUpdateListResponse(IReadOnlyList<EventUpdateResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static EventUpdateListResponse From(Page<EventUpdate> page) =>
        new([.. page.Items.Select(item => new EventUpdateResponse(item.Id, item.Text, item.SentAt))], page.Next?.Encode());
}

/// <summary>What the organizer told everyone registered.</summary>
/// <param name="UpdateId">Its identifier.</param>
/// <param name="Text">The text, to show as plain text.</param>
/// <param name="SentAt">When it was sent, in UTC.</param>
public sealed record EventUpdateResponse(Guid UpdateId, string Text, DateTimeOffset SentAt);
