using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Now.ExtendNowSession;

/// <summary>How long a running session shall be.</summary>
/// <param name="Minutes">Its whole length from its start: 60, 90 or 120.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExtendNowSessionRequest([property: JsonRequired] int Minutes);
