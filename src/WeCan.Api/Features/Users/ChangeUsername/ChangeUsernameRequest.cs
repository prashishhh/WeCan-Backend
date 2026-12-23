using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Users.ChangeUsername;

/// <summary>The new username. The account is always the caller's own.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeUsernameRequest([property: JsonRequired] string Username);
