using WeCan.Application.Features.Opportunities.Opportunities;

namespace WeCan.Api.Features.Opportunities.GetOpportunity;

/// <summary>An opportunity as the caller may see it.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="Deadline">The deadline that the publisher chose, in UTC. Null without one.</param>
/// <param name="Refusal">What staff wrote when they refused it or its last change, for its publisher, otherwise null.</param>
/// <param name="Change">A change that waits for staff, for its publisher, otherwise null.</param>
/// <param name="Application">The caller's own application, or null when they never applied.</param>
/// <param name="Saved">Whether the caller saved it.</param>
/// <param name="Waiting">How many applications wait for an answer, for its publisher, otherwise null.</param>
public sealed record OpportunityResponse(OpportunityCardResponse Card, string Description, DateTimeOffset? Deadline,
    string? Refusal, OpportunityChangeResponse? Change, OwnApplicationResponse? Application, bool Saved,
    int? Waiting)
{
    /// <summary>Maps the application's listing to the contract.</summary>
    internal static OpportunityResponse From(OpportunityDetails details) =>
        new(OpportunityCardResponse.From(details.Card), details.Description, details.Deadline, details.Refusal,
            OpportunityChangeResponse.From(details.Change),
            details.Application is { } own ? OwnApplicationResponse.From(own) : null, details.IsSaved,
            details.Waiting);
}
