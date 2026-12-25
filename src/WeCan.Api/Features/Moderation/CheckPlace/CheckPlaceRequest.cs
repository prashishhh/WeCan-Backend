using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.CheckPlace;

/// <summary>Leaving a place as it is.</summary>
/// <param name="ReportCount">The <c>reportCount</c> that the dashboard showed.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CheckPlaceRequest([property: JsonRequired] int ReportCount);
