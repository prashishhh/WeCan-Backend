namespace WeCan.Application.Features.People.BrowsePeople;

/// <summary>What the app asks People for, before it is checked.</summary>
/// <param name="Intents">Codes of the wanted intents.</param>
/// <param name="Interests">Codes of the wanted interests.</param>
/// <param name="AreaCode">The code of one city or municipality.</param>
/// <param name="MinAge">The lowest shown age.</param>
/// <param name="MaxAge">The highest shown age.</param>
/// <param name="Languages">Codes of the wanted languages.</param>
/// <param name="Cursor">The cursor of the page before, or null for the first page.</param>
/// <param name="Limit">The wanted page size, or null for the default.</param>
public sealed record BrowsePeopleCommand(IReadOnlyList<string>? Intents = null,
    IReadOnlyList<string>? Interests = null, string? AreaCode = null, int? MinAge = null, int? MaxAge = null,
    IReadOnlyList<string>? Languages = null, string? Cursor = null, int? Limit = null);
