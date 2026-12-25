using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.CorrectPlace;

/// <summary>Changes what a place says. The correction stays when the source is read again.</summary>
public sealed class CorrectPlaceHandler(ICurrentStaff caller, IPlaceDesk desk, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="placeId">The place.</param>
    /// <param name="input">Everything it should say. A value that equals the source is no correction.</param>
    /// <param name="seenReports">How many reports the place had on the caller's screen. They are answered with it.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid placeId, PlaceInput input, int seenReports,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        var (content, field) = PlaceContent.TryCreate(input);
        if (content is null || seenReports < 0)
        {
            return new DecisionResult.Invalid(content is null ? field : "reportCount");
        }

        return DecisionResult.From(await desk.CorrectAsync(placeId, content, seenReports,
            StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken));
    }
}
