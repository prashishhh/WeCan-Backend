using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.AddPlace;

/// <summary>Adds a place that OpenStreetMap does not have (decision C19).</summary>
public sealed class AddPlaceHandler(ICurrentStaff caller, IPlaceDesk desk, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="input">What the place says.</param>
    /// <param name="isListed">Whether people see it at once.</param>
    /// <param name="cancellationToken">Cancels before it is saved.</param>
    public async Task<AddPlaceResult> HandleAsync(PlaceInput input, bool isListed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new AddPlaceResult.Refused(new DecisionResult.Forbidden());
        }

        var (content, field) = PlaceContent.TryCreate(input);
        if (content is null)
        {
            return new AddPlaceResult.Refused(new DecisionResult.Invalid(field));
        }

        var id = Guid.CreateVersion7();
        var result = DecisionResult.From(await desk.AddAsync(id, content, isListed,
            StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken));
        return result is DecisionResult.Decided ? new AddPlaceResult.Added(id) : new AddPlaceResult.Refused(result);
    }
}
