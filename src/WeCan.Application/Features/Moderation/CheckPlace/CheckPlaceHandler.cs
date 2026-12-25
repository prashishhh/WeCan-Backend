using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.CheckPlace;

/// <summary>Notes that a place is right as it is. The people who reported it learn that it was reviewed.</summary>
public sealed class CheckPlaceHandler(ICurrentStaff caller, IPlaceDesk desk, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="placeId">The place.</param>
    /// <param name="seenReports">How many reports the place had on the caller's screen. They are answered with it.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid placeId, int seenReports, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        return seenReports < 0
            ? new DecisionResult.Invalid("reportCount")
            : DecisionResult.From(await desk.CheckAsync(placeId, seenReports,
                StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken));
    }
}
