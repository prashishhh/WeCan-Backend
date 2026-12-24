using WeCan.Application.Features.Staff.Accounts;

namespace WeCan.Application.Features.Staff.GetCurrentStaff;

/// <summary>The outcome of asking who is signed in. Contains no HTTP types.</summary>
public abstract record GetCurrentStaffResult
{
    private GetCurrentStaffResult() { }

    /// <summary>The signed-in member of the team, and until when sensitive actions work without a new code.</summary>
    public sealed record Found(StaffMember Member, DateTimeOffset ConfirmedUntil) : GetCurrentStaffResult;

    /// <summary>No member of the team is signed in.</summary>
    public sealed record Forbidden : GetCurrentStaffResult;
}
