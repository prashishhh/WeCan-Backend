namespace WeCan.Api.Features.Profiles.SearchAreas;

/// <summary>The areas that match a search.</summary>
/// <param name="Items">The best matches first, at most twenty. Empty when no name matches.</param>
public sealed record AreaListResponse(IReadOnlyList<AreaResponse> Items);
