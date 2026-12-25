using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>A change of a published listing that waits for staff, for its publisher.</summary>
/// <param name="Title">The new title.</param>
/// <param name="Description">The new description.</param>
/// <param name="Category">The code of the new category.</param>
/// <param name="Skills">The codes of the skills it looks for.</param>
/// <param name="Arrangement">Where people work together.</param>
/// <param name="AreaCode">The city or municipality, or null.</param>
/// <param name="SentAt">Since when it waits.</param>
public sealed record OpportunityChange(string Title, string Description, string Category, IReadOnlyList<string> Skills,
    WorkArrangement Arrangement, string? AreaCode, DateTimeOffset SentAt)
{
    /// <summary>The stable code of where people work together.</summary>
    public string ArrangementCode => OpportunityCodes.Code(Arrangement);
}
