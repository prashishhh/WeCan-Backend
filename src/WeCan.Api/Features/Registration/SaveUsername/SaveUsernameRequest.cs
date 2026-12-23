using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.SaveUsername;

/// <summary>The proposed handle. Ownership and availability are determined by the server.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveUsernameRequest([property: JsonRequired] string Username);
