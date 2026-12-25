using Microsoft.AspNetCore.Mvc;
using WeCan.Application.Features.Places.BrowsePlaces;

namespace WeCan.Api.Features.Places.BrowsePlaces;

/// <summary>The filter and the page of the list, as the address names them.</summary>
public sealed record BrowsePlacesQuery
{
    /// <summary>The code of a wanted category. It can be repeated.</summary>
    [FromQuery(Name = "category")]
    public string[]? Categories { get; init; }

    /// <summary>The code of one city or municipality.</summary>
    [FromQuery(Name = "area")]
    public string? AreaCode { get; init; }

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
    internal BrowsePlacesCommand ToCommand() => new(Categories, AreaCode, Text, Cursor, Limit);
}
