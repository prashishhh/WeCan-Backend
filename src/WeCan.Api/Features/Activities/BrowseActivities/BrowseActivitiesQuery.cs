using Microsoft.AspNetCore.Mvc;
using WeCan.Application.Features.Activities.BrowseActivities;

namespace WeCan.Api.Features.Activities.BrowseActivities;

/// <summary>The filter and the page of the list, as the address names them.</summary>
public sealed record BrowseActivitiesQuery
{
    /// <summary>The code of a wanted category. It can be repeated.</summary>
    [FromQuery(Name = "category")]
    public string[]? Categories { get; init; }

    /// <summary>The code of one city or municipality.</summary>
    [FromQuery(Name = "area")]
    public string? AreaCode { get; init; }

    /// <summary>The earliest start.</summary>
    [FromQuery(Name = "from")]
    public DateTimeOffset? From { get; init; }

    /// <summary>The moment before which an activity starts.</summary>
    [FromQuery(Name = "to")]
    public DateTimeOffset? To { get; init; }

    /// <summary>The community that the activities belong to.</summary>
    [FromQuery(Name = "community")]
    public Guid? CommunityId { get; init; }

    /// <summary>The place that they take place at.</summary>
    [FromQuery(Name = "place")]
    public Guid? PlaceId { get; init; }

    /// <summary>What to search for.</summary>
    [FromQuery(Name = "q")]
    public string? Text { get; init; }

    /// <summary>The cursor of the page before.</summary>
    [FromQuery(Name = "cursor")]
    public string? Cursor { get; init; }

    /// <summary>The wanted page size.</summary>
    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }

    /// <summary>Maps the address to the application's command.</summary>
    internal BrowseActivitiesCommand ToCommand() =>
        new(Categories, AreaCode, From, To, CommunityId, PlaceId, Text, Cursor, Limit);
}
