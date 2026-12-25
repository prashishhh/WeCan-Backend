using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.RefuseContent;

/// <summary>What the owner is told.</summary>
/// <param name="Message">Up to 500 characters. The owner reads it beside their draft, so it says what to change.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RefuseContentRequest([property: JsonRequired] string Message);
