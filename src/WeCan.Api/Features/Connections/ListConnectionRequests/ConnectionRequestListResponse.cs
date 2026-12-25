using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Connections.ListConnectionRequests;

/// <summary>One page of waiting requests in one direction.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record ConnectionRequestListResponse(IReadOnlyList<ConnectionRequestResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static ConnectionRequestListResponse From(Page<WaitingRequest> page) => new(
        [.. page.Items.Select(item => new ConnectionRequestResponse(item.Id, PersonResponse.From(item.Person),
            item.Introduction, item.SentAt, item.ExpiresAt))],
        page.Next?.Encode());
}

/// <summary>A request that waits for an answer.</summary>
/// <param name="RequestId">Its identifier.</param>
/// <param name="Person">The sender of a received request, or the person who was asked.</param>
/// <param name="Introduction">The sender's words, or null.</param>
/// <param name="SentAt">When it was sent, in UTC.</param>
/// <param name="ExpiresAt">When it stops waiting, in UTC.</param>
public sealed record ConnectionRequestResponse(Guid RequestId, PersonResponse Person, string? Introduction,
    DateTimeOffset SentAt, DateTimeOffset ExpiresAt);
