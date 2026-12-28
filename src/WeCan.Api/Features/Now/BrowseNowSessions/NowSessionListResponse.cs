using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Now.BrowseNowSessions;

/// <summary>One page of the people who are free right now.</summary>
/// <param name="Items">The newest session first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record NowSessionListResponse(IReadOnlyList<NowSessionResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static NowSessionListResponse From(Page<NowCard> page) =>
        new([.. page.Items.Select(NowSessionResponse.From)], page.Next?.Encode());
}
