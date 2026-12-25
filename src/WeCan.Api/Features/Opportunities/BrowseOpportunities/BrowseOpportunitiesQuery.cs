using Microsoft.AspNetCore.Mvc;
using WeCan.Application.Features.Opportunities.BrowseOpportunities;

namespace WeCan.Api.Features.Opportunities.BrowseOpportunities;

/// <summary>The filter and the page of the list, as the address names them.</summary>
public sealed record BrowseOpportunitiesQuery
{
    /// <summary>The code of a wanted category. It can be repeated.</summary>
    [FromQuery(Name = "category")]
    public string[]? Categories { get; init; }

    /// <summary>The code of a skill. It can be repeated, and a listing that looks for one of them matches.</summary>
    [FromQuery(Name = "skill")]
    public string[]? Skills { get; init; }

    /// <summary>in_person, remote or both.</summary>
    [FromQuery(Name = "workArrangement")]
    public string? WorkArrangement { get; init; }

    /// <summary>The code of one city or municipality.</summary>
    [FromQuery(Name = "area")]
    public string? AreaCode { get; init; }

    /// <summary>The community that the listings belong to.</summary>
    [FromQuery(Name = "community")]
    public Guid? CommunityId { get; init; }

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
    internal BrowseOpportunitiesCommand ToCommand() =>
        new(Categories, Skills, WorkArrangement, AreaCode, CommunityId, Text, Cursor, Limit);
}
