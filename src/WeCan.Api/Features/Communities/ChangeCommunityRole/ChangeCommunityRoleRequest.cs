using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Communities.ChangeCommunityRole;

/// <summary>The new role of a member.</summary>
/// <param name="Role">member, moderator or admin.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeCommunityRoleRequest([property: JsonRequired] string Role);
