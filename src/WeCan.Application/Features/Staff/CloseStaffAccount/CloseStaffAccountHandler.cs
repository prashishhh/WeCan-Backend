using WeCan.Application.Features.Staff.Accounts;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.CloseStaffAccount;

/// <summary>Closes the account of someone who leaves the team. Their past actions stay on record.</summary>
public sealed class CloseStaffAccountHandler(ICurrentStaff caller, IStaffAccounts accounts, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<CloseStaffAccountResult> HandleAsync(Guid staffId, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { IsManager: true } access)
        {
            return new CloseStaffAccountResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        if (!StaffRules.IsConfirmed(access.ConfirmedAt, now))
        {
            return new CloseStaffAccountResult.ConfirmationRequired();
        }

        if (staffId == access.StaffId)
        {
            return new CloseStaffAccountResult.Oneself();
        }

        if (ActionReason.TryCreate(reason) is not { } why)
        {
            return new CloseStaffAccountResult.Invalid("reason");
        }

        return await accounts.CloseAsync(staffId, new StaffChange(access.StaffId, why, now), cancellationToken) switch
        {
            StaffChangeOutcome.Changed => new CloseStaffAccountResult.Closed(),
            StaffChangeOutcome.NotFound => new CloseStaffAccountResult.NotFound(),
            StaffChangeOutcome.NotAllowed => new CloseStaffAccountResult.Forbidden(),
            _ => throw new InvalidOperationException("Unexpected close outcome.")
        };
    }
}
