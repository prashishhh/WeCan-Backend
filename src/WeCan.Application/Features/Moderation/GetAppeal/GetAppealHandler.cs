using WeCan.Application.Features.Moderation.Appeals;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.GetAppeal;

/// <summary>Opens an appeal from the waiting list.</summary>
public sealed class GetAppealHandler(ICurrentStaff caller, IAppeals appeals, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetAppealResult> HandleAsync(Guid appealId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new GetAppealResult.Forbidden();
        }

        return await appeals.OpenAsync(access.StaffId, appealId, clock.GetUtcNow(), cancellationToken) is { } appeal
            ? new GetAppealResult.Found(appeal)
            : new GetAppealResult.NotFound();
    }
}
