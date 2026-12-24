using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.Accounts;

/// <summary>One staff account, as the team sees it.</summary>
/// <param name="Id">The account.</param>
/// <param name="Name">The person's name.</param>
/// <param name="Email">The address they sign in with.</param>
/// <param name="Role">What they may do.</param>
/// <param name="Status">Whether they can sign in.</param>
/// <param name="Username">The username of their own WeCan account, when one is linked.</param>
/// <param name="CreatedAt">When they were invited.</param>
/// <param name="ClosedAt">When the account was closed.</param>
public sealed record StaffMember(Guid Id, string Name, string Email, StaffRole Role, StaffStatus Status,
    string? Username, DateTimeOffset CreatedAt, DateTimeOffset? ClosedAt)
{
    /// <summary>The stable code of the role.</summary>
    public string RoleCode => StaffRules.Code(Role);

    /// <summary>The stable code of the state.</summary>
    public string StatusCode => StaffRules.Code(Status);
}
