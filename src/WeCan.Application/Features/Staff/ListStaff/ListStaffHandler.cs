using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Staff.ListStaff;

/// <summary>Lists the team for a manager, closed accounts included.</summary>
public sealed class ListStaffHandler(ICurrentStaff caller, IStaffAccounts accounts)
{
    /// <summary>Returns null when the caller is not a manager.</summary>
    public async Task<IReadOnlyList<StaffMember>?> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { IsManager: true } ? await accounts.ListAsync(cancellationToken) : null;
    }
}
