using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Events.SendEventUpdate;

/// <summary>A new update.</summary>
/// <param name="ClientUpdateId">A random UUID created once per update, the same for every attempt to send it.</param>
/// <param name="Text">Up to 1,000 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SendEventUpdateRequest([property: JsonRequired] Guid ClientUpdateId,
    [property: JsonRequired] string Text);
