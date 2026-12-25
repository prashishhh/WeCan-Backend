using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.HidePlace;

/// <summary>Taking a place off the list.</summary>
/// <param name="ReportCount">The <c>reportCount</c> that the dashboard showed.</param>
/// <param name="Reason">Why, up to 500 characters. It is kept on record for the team.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HidePlaceRequest([property: JsonRequired] int ReportCount,
    [property: JsonRequired] string Reason);
