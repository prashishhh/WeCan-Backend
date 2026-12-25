namespace WeCan.Application.Features.Communities.BrowseCommunities;

/// <summary>The filter and the page of the list, as the app sent them.</summary>
/// <param name="Categories">Codes of wanted categories.</param>
/// <param name="AreaCode">The code of one city or municipality.</param>
/// <param name="Scope">The code of one scope.</param>
/// <param name="Text">What to search for.</param>
/// <param name="Cursor">The cursor of the page before.</param>
/// <param name="Limit">The wanted page size.</param>
public sealed record BrowseCommunitiesCommand(IReadOnlyList<string>? Categories, string? AreaCode, string? Scope,
    string? Text, string? Cursor, int? Limit);
