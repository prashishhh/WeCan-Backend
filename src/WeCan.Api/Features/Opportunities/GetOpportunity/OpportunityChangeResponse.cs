using WeCan.Application.Features.Opportunities.Opportunities;

namespace WeCan.Api.Features.Opportunities.GetOpportunity;

/// <summary>A change of a published opportunity that waits for staff. An app fills its form with it.</summary>
/// <param name="Title">The new title.</param>
/// <param name="Description">The new description.</param>
/// <param name="Category">The code of the new category.</param>
/// <param name="Skills">The codes of the skills it looks for.</param>
/// <param name="WorkArrangement">Where people work together: in_person, remote or both.</param>
/// <param name="AreaCode">The city or municipality, or null.</param>
/// <param name="SentAt">Since when it waits, in UTC.</param>
public sealed record OpportunityChangeResponse(string Title, string Description, string Category,
    IReadOnlyList<string> Skills, string WorkArrangement, string? AreaCode, DateTimeOffset SentAt)
{
    /// <summary>Maps the application's change to the contract.</summary>
    internal static OpportunityChangeResponse? From(OpportunityChange? change) => change is null ? null
        : new(change.Title, change.Description, change.Category, change.Skills,
            change.ArrangementCode, change.AreaCode, change.SentAt);
}
