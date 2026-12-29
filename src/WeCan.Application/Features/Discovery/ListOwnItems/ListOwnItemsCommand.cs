namespace WeCan.Application.Features.Discovery.ListOwnItems;

/// <summary>Which list and which page of it, as the app sent them.</summary>
/// <param name="Type">The code of the type.</param>
/// <param name="When"><c>current</c>, which is the default, or <c>past</c>.</param>
/// <param name="NeedsAnswer">Whether to list only what waits for an answer of the person.</param>
/// <param name="Cursor">The cursor of the page before.</param>
/// <param name="Limit">The wanted page size.</param>
public sealed record ListOwnItemsCommand(string? Type, string? When, bool NeedsAnswer, string? Cursor, int? Limit);
