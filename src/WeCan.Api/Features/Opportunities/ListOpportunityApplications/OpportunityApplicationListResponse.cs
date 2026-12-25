using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Opportunities.ListOpportunityApplications;

/// <summary>One page of the applications to a listing.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record OpportunityApplicationListResponse(IReadOnlyList<OpportunityApplicationResponse> Items,
    string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static OpportunityApplicationListResponse From(Page<OpportunityApplication> page) => new(
        [.. page.Items.Select(item => new OpportunityApplicationResponse(item.Id, GroupPersonResponse.From(item.Person),
            item.StateCode, item.Introduction, item.ConversationId, item.AppliedAt))],
        page.Next?.Encode());
}

/// <summary>One application, as the publisher reads it.</summary>
/// <param name="ApplicationId">Its identifier.</param>
/// <param name="Person">Who applied.</param>
/// <param name="Status">pending, accepted or declined.</param>
/// <param name="Introduction">What they wrote, or null after staff removed it.</param>
/// <param name="ConversationId">The chat of the two people once it is accepted, otherwise null.</param>
/// <param name="AppliedAt">When it was sent, in UTC.</param>
public sealed record OpportunityApplicationResponse(Guid ApplicationId, GroupPersonResponse Person, string Status,
    string? Introduction, Guid? ConversationId, DateTimeOffset AppliedAt);
