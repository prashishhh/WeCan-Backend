using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Users.ChangeDisplayName;

/// <summary>The new public display name. The account is always the caller's own.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeDisplayNameRequest([property: JsonRequired] string DisplayName);
