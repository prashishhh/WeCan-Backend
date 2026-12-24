using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Activities.InviteToActivity;

/// <summary>The person a host invites.</summary>
/// <param name="UserId">One of the host's connections.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InviteToActivityRequest([property: JsonRequired] Guid UserId);
