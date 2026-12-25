using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Activities.BrowseActivities;

/// <summary>One page of activities.</summary>
/// <param name="Items">The soonest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record ActivityListResponse(IReadOnlyList<ActivityCardResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static ActivityListResponse From(Page<ActivityCard> page) =>
        new([.. page.Items.Select(ActivityCardResponse.From)], page.Next?.Encode());
}
