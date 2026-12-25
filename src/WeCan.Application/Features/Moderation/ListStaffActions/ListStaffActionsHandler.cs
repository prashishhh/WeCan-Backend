using WeCan.Application.Features.Moderation.ActionRecord;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Moderation.ListStaffActions;

/// <summary>Shows a manager what the team did.</summary>
public sealed class ListStaffActionsHandler(ICurrentStaff caller, IStaffActionRecord record)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="staffId">Only the actions of this member of the team, or null for all.</param>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListStaffActionsResult> HandleAsync(Guid? staffId, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { IsManager: true } access)
        {
            return new ListStaffActionsResult.Forbidden();
        }

        return PageRequest.TryCreate(cursor, limit) is { } page
            ? new ListStaffActionsResult.Found(
                await record.ListAsync(access.StaffId, staffId, page, cancellationToken))
            : new ListStaffActionsResult.Invalid();
    }
}
