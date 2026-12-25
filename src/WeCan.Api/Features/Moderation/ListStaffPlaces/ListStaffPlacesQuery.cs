using Microsoft.AspNetCore.Mvc;
using WeCan.Application.Features.Moderation.ListStaffPlaces;

namespace WeCan.Api.Features.Moderation.ListStaffPlaces;

/// <summary>The filter and the page of the list, as the address names them.</summary>
public sealed record ListStaffPlacesQuery
{
    /// <summary>A part of the name.</summary>
    [FromQuery(Name = "name")]
    public string? Name { get; init; }

    /// <summary>The code of a state.</summary>
    [FromQuery(Name = "status")]
    public string? Status { get; init; }

    /// <summary>The code of one city or municipality.</summary>
    [FromQuery(Name = "area")]
    public string? AreaCode { get; init; }

    /// <summary>The cursor of the page before.</summary>
    [FromQuery(Name = "cursor")]
    public string? Cursor { get; init; }

    /// <summary>The wanted page size.</summary>
    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }

    /// <summary>Maps the address to the application's command.</summary>
    internal ListStaffPlacesCommand ToCommand() => new(Name, Status, AreaCode, Cursor, Limit);
}
