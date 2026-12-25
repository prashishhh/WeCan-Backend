using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.ListPlace;

/// <summary>Shows a place to everybody: a draft, a hidden one, or one that the source lost and that still exists.</summary>
public sealed class ListPlaceHandler(ICurrentStaff caller, IPlaceDesk desk, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<DecisionResult> HandleAsync(Guid placeId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { } access
            ? DecisionResult.From(await desk.ListPlaceAsync(placeId,
                StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken))
            : new DecisionResult.Forbidden();
    }
}
