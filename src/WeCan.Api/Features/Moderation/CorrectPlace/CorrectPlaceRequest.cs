using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.CorrectPlace;

/// <summary>What a place should say.</summary>
/// <param name="Content">Every value, also those that stay.</param>
/// <param name="ReportCount">The <c>reportCount</c> that the dashboard showed.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorrectPlaceRequest([property: JsonRequired] PlaceContentRequest Content,
    [property: JsonRequired] int ReportCount);
