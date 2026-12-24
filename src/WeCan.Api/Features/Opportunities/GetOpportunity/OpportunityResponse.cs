using WeCan.Application.Features.Opportunities.Opportunities;

namespace WeCan.Api.Features.Opportunities.GetOpportunity;

/// <summary>An opportunity as the caller may see it.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="Deadline">The deadline that the publisher chose, in UTC. Null without one.</param>
/// <param name="Refusal">What staff wrote when they refused it, for its publisher, otherwise null.</param>
public sealed record OpportunityResponse(OpportunityCardResponse Card, string Description, DateTimeOffset? Deadline,
    string? Refusal)
{
    /// <summary>Maps the application's listing to the contract.</summary>
    internal static OpportunityResponse From(OpportunityDetails details) =>
        new(OpportunityCardResponse.From(details.Card), details.Description, details.Deadline, details.Refusal);
}
