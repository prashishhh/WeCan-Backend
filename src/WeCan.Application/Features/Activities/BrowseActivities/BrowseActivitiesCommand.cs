namespace WeCan.Application.Features.Activities.BrowseActivities;

/// <summary>The filter and the page of the list, as the app sent them.</summary>
/// <param name="Categories">Codes of wanted categories.</param>
/// <param name="AreaCode">The code of one city or municipality.</param>
/// <param name="From">The earliest start.</param>
/// <param name="To">The moment before which an activity starts.</param>
/// <param name="CommunityId">The community the activities belong to.</param>
/// <param name="PlaceId">The place they take place at.</param>
/// <param name="Text">What to search for.</param>
/// <param name="Cursor">The cursor of the page before.</param>
/// <param name="Limit">The wanted page size.</param>
public sealed record BrowseActivitiesCommand(IReadOnlyList<string>? Categories, string? AreaCode, DateTimeOffset? From,
    DateTimeOffset? To, Guid? CommunityId, Guid? PlaceId, string? Text, string? Cursor, int? Limit);
