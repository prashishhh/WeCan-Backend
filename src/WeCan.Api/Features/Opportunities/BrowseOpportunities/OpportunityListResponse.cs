using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Opportunities.BrowseOpportunities;

/// <summary>One page of opportunities.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record OpportunityListResponse(IReadOnlyList<OpportunityCardResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static OpportunityListResponse From(Page<OpportunityCard> page) =>
        new([.. page.Items.Select(OpportunityCardResponse.From)], page.Next?.Encode());
}
