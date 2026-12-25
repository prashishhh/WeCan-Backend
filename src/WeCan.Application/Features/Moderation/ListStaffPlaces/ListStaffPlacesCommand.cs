namespace WeCan.Application.Features.Moderation.ListStaffPlaces;

/// <summary>The filter and the page of the list, as the dashboard sent them.</summary>
/// <param name="Name">A part of the name.</param>
/// <param name="State">The code of a state.</param>
/// <param name="AreaCode">The code of one city or municipality.</param>
/// <param name="Cursor">The cursor of the page before.</param>
/// <param name="Limit">The wanted page size.</param>
public sealed record ListStaffPlacesCommand(string? Name, string? State, string? AreaCode, string? Cursor, int? Limit);
