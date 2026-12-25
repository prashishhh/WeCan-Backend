using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.AddPlace;

/// <summary>A place that OpenStreetMap does not have.</summary>
/// <param name="Content">What it says.</param>
/// <param name="Listed">Whether people see it at once. Otherwise it is a draft.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddPlaceRequest([property: JsonRequired] PlaceContentRequest Content,
    [property: JsonRequired] bool Listed);

/// <summary>The saved place.</summary>
/// <param name="PlaceId">Its identifier.</param>
public sealed record AddPlaceResponse(Guid PlaceId);
