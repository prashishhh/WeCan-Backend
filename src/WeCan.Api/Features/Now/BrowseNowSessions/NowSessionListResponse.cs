using WeCan.Api.Features.Connections;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Now.BrowseNowSessions;

/// <summary>One page of the people who are free right now.</summary>
/// <param name="Items">The newest session first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record NowSessionListResponse(IReadOnlyList<NowSessionResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static NowSessionListResponse From(Page<NowCard> page) => new(
        [.. page.Items.Select(item => new NowSessionResponse(item.Id, PersonResponse.From(item.Person),
            NowDetailsResponse.From(item.Details), item.Invited))],
        page.Next?.Encode());
}

/// <summary>Someone who is free right now.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="Person">Its publisher.</param>
/// <param name="Details">What it says.</param>
/// <param name="Invited">Whether the caller sent an invitation to this session before. A second one is refused.</param>
public sealed record NowSessionResponse(Guid SessionId, PersonResponse Person, NowDetailsResponse Details,
    bool Invited);
