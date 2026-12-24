using WeCan.Application.Features.Staff.Accounts;

namespace WeCan.Api.Features.Staff;

/// <summary>One member of the team.</summary>
/// <param name="StaffId">The staff account.</param>
/// <param name="Name">The person's name.</param>
/// <param name="Email">The address they sign in with.</param>
/// <param name="Role">staff or manager.</param>
/// <param name="Status">invited, active or closed.</param>
/// <param name="Username">Their own WeCan username, or null when no account is linked.</param>
/// <param name="CreatedAt">When they were invited.</param>
/// <param name="ClosedAt">When the account was closed, or null.</param>
public sealed record StaffMemberResponse(Guid StaffId, string Name, string Email, string Role, string Status,
    string? Username, DateTimeOffset CreatedAt, DateTimeOffset? ClosedAt)
{
    internal static StaffMemberResponse From(StaffMember member) => new(member.Id, member.Name, member.Email,
        member.RoleCode, member.StatusCode, member.Username, member.CreatedAt, member.ClosedAt);
}
