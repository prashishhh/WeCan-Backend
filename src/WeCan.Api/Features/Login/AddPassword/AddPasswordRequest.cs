using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Login.AddPassword;

/// <summary>The password to add. The account is always the caller's own.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddPasswordRequest([property: JsonRequired] string Password);
