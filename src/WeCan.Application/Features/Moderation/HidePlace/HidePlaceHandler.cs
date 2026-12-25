using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.HidePlace;

/// <summary>Takes a place off the list, for example because it closed for good. A refresh never brings it back.</summary>
public sealed class HidePlaceHandler(ICurrentStaff caller, IPlaceDesk desk, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="placeId">The place.</param>
    /// <param name="seenReports">How many reports the place had on the caller's screen. They are answered with it.</param>
    /// <param name="reason">Why, for the team only.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid placeId, int seenReports, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        if (seenReports < 0)
        {
            return new DecisionResult.Invalid("reportCount");
        }

        return StaffDecision.TryCreate(access, reason, clock.GetUtcNow()) is { } decision
            ? DecisionResult.From(await desk.HideAsync(placeId, seenReports, decision, cancellationToken))
            : new DecisionResult.Invalid("reason");
    }
}
