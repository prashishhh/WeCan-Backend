using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.People.BrowsePeopleCards;

/// <summary>The next cards.</summary>
/// <param name="Items">The best fitting first. Empty when nobody is left for this filter.</param>
public sealed record PeopleCardsResponse(IReadOnlyList<PersonCardResponse> Items)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static PeopleCardsResponse From(RankedPage<PersonCard> page) =>
        new([.. page.Items.Select(PersonCardResponse.From)]);
}
