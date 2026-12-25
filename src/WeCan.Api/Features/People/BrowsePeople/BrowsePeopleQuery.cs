using Microsoft.AspNetCore.Mvc;
using WeCan.Application.Features.People.BrowsePeople;

namespace WeCan.Api.Features.People.BrowsePeople;

/// <summary>The filter and the page of the list, as the address names them.</summary>
public sealed record BrowsePeopleQuery
{
    /// <summary>A wanted intent. It can be repeated.</summary>
    [FromQuery(Name = "intent")]
    public string[]? Intents { get; init; }

    /// <summary>The code of a wanted interest. It can be repeated.</summary>
    [FromQuery(Name = "interest")]
    public string[]? Interests { get; init; }

    /// <summary>The code of one city or municipality.</summary>
    [FromQuery(Name = "area")]
    public string? AreaCode { get; init; }

    /// <summary>The lowest age.</summary>
    [FromQuery(Name = "minAge")]
    public int? MinAge { get; init; }

    /// <summary>The highest age.</summary>
    [FromQuery(Name = "maxAge")]
    public int? MaxAge { get; init; }

    /// <summary>The code of a wanted language. It can be repeated.</summary>
    [FromQuery(Name = "language")]
    public string[]? Languages { get; init; }

    /// <summary>The cursor of the page before.</summary>
    [FromQuery(Name = "cursor")]
    public string? Cursor { get; init; }

    /// <summary>The wanted page size.</summary>
    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }

    /// <summary>Maps the address to the application's command.</summary>
    internal BrowsePeopleCommand ToCommand() =>
        new(Intents, Interests, AreaCode, MinAge, MaxAge, Languages, Cursor, Limit);
}
