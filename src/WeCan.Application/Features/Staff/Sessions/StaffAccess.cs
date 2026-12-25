using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.Sessions;

/// <summary>The signed-in member of the team behind a request.</summary>
/// <param name="SessionId">The session that made the request.</param>
/// <param name="StaffId">The staff account.</param>
/// <param name="Role">What the account may do, read from the database for this request.</param>
/// <param name="ConfirmedAt">When a code from the authenticator app was last given.</param>
public sealed record StaffAccess(Guid SessionId, Guid StaffId, StaffRole Role, DateTimeOffset ConfirmedAt)
{
    /// <summary>Whether the account may do what only a manager may.</summary>
    public bool IsManager => Role == StaffRole.Manager;
}
