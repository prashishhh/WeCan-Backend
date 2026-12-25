using WeCan.Application.Features.Moderation.WaitingList;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.ListReviewQueue;

/// <summary>Shows what waits for staff. The list is worked from the top, so it has no further pages.</summary>
public sealed class ListReviewQueueHandler(ICurrentStaff caller, IWaitingList waiting)
{
    /// <summary>Runs the operation. Returns null when the caller is not on the team.</summary>
    public async Task<WaitingWork?> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { } access
            ? await waiting.ListAsync(access.StaffId, ModerationRules.QueueShown, cancellationToken) : null;
    }
}
