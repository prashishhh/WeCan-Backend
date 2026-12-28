using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.RemovePlaceCover;

/// <summary>Takes the cover of a place away. The app then shows the category instead.</summary>
public sealed class RemovePlaceCoverHandler(ICurrentStaff caller, IPlaceDesk desk, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<DecisionResult> HandleAsync(Guid placeId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is { } access
            ? DecisionResult.From(await desk.RemoveCoverAsync(placeId,
                StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken))
            : new DecisionResult.Forbidden();
    }
}
