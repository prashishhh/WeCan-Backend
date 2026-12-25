namespace WeCan.Application.Features.Opportunities.BrowseOpportunities;

/// <summary>The filter and the page of the list, as the app sent them.</summary>
/// <param name="Categories">Codes of wanted categories.</param>
/// <param name="Skills">Codes of skills, of which a listing looks for at least one.</param>
/// <param name="WorkArrangement">The code of how people work together.</param>
/// <param name="AreaCode">The code of one city or municipality.</param>
/// <param name="CommunityId">The community the listings belong to.</param>
/// <param name="Text">What to search for.</param>
/// <param name="Cursor">The cursor of the page before.</param>
/// <param name="Limit">The wanted page size.</param>
public sealed record BrowseOpportunitiesCommand(IReadOnlyList<string>? Categories, IReadOnlyList<string>? Skills,
    string? WorkArrangement, string? AreaCode, Guid? CommunityId, string? Text, string? Cursor, int? Limit);
