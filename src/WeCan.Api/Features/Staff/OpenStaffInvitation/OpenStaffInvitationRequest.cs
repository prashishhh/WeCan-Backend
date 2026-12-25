using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Staff.OpenStaffInvitation;

/// <summary>Opens an invitation.</summary>
/// <param name="Token">The part of the invitation link after the #.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenStaffInvitationRequest([property: JsonRequired] string Token);
