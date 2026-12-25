using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Staff.AcceptStaffInvitation;

/// <summary>Uses an invitation.</summary>
/// <param name="Token">The part of the invitation link after the #.</param>
/// <param name="Password">The new password, 15 to 128 characters.</param>
/// <param name="Code">The current code of the authenticator app, which proves that it holds the shown secret.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AcceptStaffInvitationRequest(
    [property: JsonRequired] string Token,
    [property: JsonRequired] string Password,
    [property: JsonRequired] string Code);
