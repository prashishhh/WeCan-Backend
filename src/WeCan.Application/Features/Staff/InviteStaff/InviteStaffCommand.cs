namespace WeCan.Application.Features.Staff.InviteStaff;

/// <summary>A person to invite to the team.</summary>
/// <param name="Email">The address that gets the invitation.</param>
/// <param name="Name">The person's name.</param>
/// <param name="Role">The code of the role: staff or manager.</param>
/// <param name="Username">Their own WeCan username, when they have an account.</param>
/// <param name="HasNoAccount">True when they have none. One of the two is always answered.</param>
/// <param name="Reason">Why they join.</param>
public sealed record InviteStaffCommand(string? Email, string? Name, string? Role, string? Username,
    bool HasNoAccount, string? Reason);
