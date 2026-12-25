using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Staff.InviteStaff;

/// <summary>A person to invite to the team.</summary>
/// <param name="Email">The address that gets the invitation and signs in.</param>
/// <param name="Name">The person's name, up to 80 characters, shown to the team only.</param>
/// <param name="Role">staff or manager. Only a manager can ban and manage the team.</param>
/// <param name="Reason">Why they join, up to 500 characters. It is kept on record.</param>
/// <param name="Username">
/// Their own WeCan username, so that cases about them go to somebody else. Required unless hasNoAccount is true.
/// </param>
/// <param name="HasNoAccount">True when they have no WeCan account. It cannot be sent together with username.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InviteStaffRequest(
    [property: JsonRequired] string Email,
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Role,
    [property: JsonRequired] string Reason,
    string? Username = null,
    bool HasNoAccount = false);
