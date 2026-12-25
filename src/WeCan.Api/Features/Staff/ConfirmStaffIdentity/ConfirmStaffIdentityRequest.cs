using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Staff.ConfirmStaffIdentity;

/// <summary>A new code before a sensitive action.</summary>
/// <param name="Code">The current six-digit code of the authenticator app.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmStaffIdentityRequest([property: JsonRequired] string Code);
