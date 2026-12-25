using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Now.SendNowInvitation;

/// <summary>An invitation to the publisher of a session. The sender is always the caller.</summary>
/// <param name="Note">Optional words for them, up to 140 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SendNowInvitationRequest(string? Note = null);
