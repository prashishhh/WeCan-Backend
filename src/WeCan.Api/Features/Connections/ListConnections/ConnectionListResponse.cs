using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Connections.ListConnections;

/// <summary>One page of the caller's connections.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record ConnectionListResponse(IReadOnlyList<ConnectionResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static ConnectionListResponse From(Page<ConnectedPerson> page) => new(
        [.. page.Items.Select(item =>
            new ConnectionResponse(item.Id, PersonResponse.From(item.Person), item.ConversationId,
                item.ConnectedAt))],
        page.Next?.Encode());
}

/// <summary>One connection.</summary>
/// <param name="ConnectionId">Its identifier, which is the one of the request it came from.</param>
/// <param name="Person">The other person.</param>
/// <param name="ConversationId">The chat of the two people, opened with chat:use.</param>
/// <param name="ConnectedAt">When the request was accepted, in UTC.</param>
public sealed record ConnectionResponse(Guid ConnectionId, PersonResponse Person, Guid ConversationId,
    DateTimeOffset ConnectedAt);
