using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.GetCurrentStaff;

/// <summary>Tells the dashboard who is signed in and what they may do.</summary>
public sealed class GetCurrentStaffHandler(ICurrentStaff caller, IStaffAccounts accounts)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetCurrentStaffResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { } access
            && await accounts.FindAsync(access.StaffId, cancellationToken) is { } member
                ? new GetCurrentStaffResult.Found(member, access.ConfirmedAt + StaffRules.ConfirmedFor)
                : new GetCurrentStaffResult.Forbidden();
    }
}
