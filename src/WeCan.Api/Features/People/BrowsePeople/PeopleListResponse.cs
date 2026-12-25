using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.People.BrowsePeople;

/// <summary>One page of people.</summary>
/// <param name="Items">The best fitting first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record PeopleListResponse(IReadOnlyList<PersonCardResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static PeopleListResponse From(RankedPage<PersonCard> page) =>
        new([.. page.Items.Select(PersonCardResponse.From)], page.NextCursor);
}
