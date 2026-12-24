using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Connections.SendConnectionRequest;

/// <summary>A request to connect with one person. The sender is always the caller.</summary>
/// <param name="UserId">The person to ask.</param>
/// <param name="Introduction">Optional words for them, up to 200 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SendConnectionRequestRequest(
    [property: JsonRequired] Guid UserId,
    string? Introduction = null);
