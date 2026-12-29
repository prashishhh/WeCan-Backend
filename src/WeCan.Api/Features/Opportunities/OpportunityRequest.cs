using System.Text.Json.Serialization;
using WeCan.Application.Features.Opportunities.Opportunities;

namespace WeCan.Api.Features.Opportunities;

/// <summary>What a publisher enters. A change sends every field again.</summary>
/// <param name="Title">Up to 80 characters on one line.</param>
/// <param name="Description">Up to 2,000 characters.</param>
/// <param name="Category">A code from GET /opportunities/categories.</param>
/// <param name="WorkArrangement">in_person, remote or both.</param>
/// <param name="Skills">Up to 10 codes from GET /opportunities/skills, or null for none.</param>
/// <param name="AreaCode">A city or municipality. Required unless workArrangement is remote.</param>
/// <param name="Deadline">In the future, at most 180 days ahead. Null for 60 days from the first publication.</param>
/// <param name="CommunityId">A community of the caller that it belongs to, or null.</param>
/// <param name="ClientOpportunityId">
/// A random identifier from the app, the same for every attempt to save this draft, so that a lost answer never makes a
/// second one. Only creating uses it.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpportunityRequest(
    [property: JsonRequired] string Title,
    [property: JsonRequired] string Description,
    [property: JsonRequired] string Category,
    [property: JsonRequired] string WorkArrangement,
    IReadOnlyList<string>? Skills = null,
    string? AreaCode = null,
    DateTimeOffset? Deadline = null,
    Guid? CommunityId = null,
    Guid? ClientOpportunityId = null)
{
    /// <summary>Maps the request to the application's command.</summary>
    internal OpportunityCommand ToCommand() =>
        new(Title, Description, Category, Skills, WorkArrangement, AreaCode, Deadline, CommunityId);
}
