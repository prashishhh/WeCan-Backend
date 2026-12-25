using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>What a publisher entered, as the app sent it.</summary>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Category">The code of a category.</param>
/// <param name="Skills">The codes of the skills it looks for, or null for none.</param>
/// <param name="WorkArrangement">Where people work together.</param>
/// <param name="AreaCode">The code of a city or municipality, or null.</param>
/// <param name="Deadline">When it closes, or null for the usual time.</param>
/// <param name="CommunityId">The community it belongs to, or null.</param>
public sealed record OpportunityCommand(string? Title, string? Description, string? Category,
    IReadOnlyList<string>? Skills, string? WorkArrangement, string? AreaCode, DateTimeOffset? Deadline,
    Guid? CommunityId);

/// <summary>What a publisher entered, after every check that needs no stored data.</summary>
/// <param name="Title">The cleaned title, on one line.</param>
/// <param name="Description">The cleaned description.</param>
/// <param name="CategoryCode">Has the form of a code. The database knows whether it exists.</param>
/// <param name="Skills">The same, each once.</param>
/// <param name="Arrangement">Where people work together.</param>
/// <param name="AreaCode">Has the form of a code, or null for remote work without an area.</param>
/// <param name="Deadline">When it closes, in UTC, or null for the usual time.</param>
/// <param name="CommunityId">The community it belongs to, or null. The database knows whether the publisher is in it.</param>
public sealed record Listing(string Title, string Description, string CategoryCode, IReadOnlyList<string> Skills,
    WorkArrangement Arrangement, string? AreaCode, DateTimeOffset? Deadline, Guid? CommunityId);
