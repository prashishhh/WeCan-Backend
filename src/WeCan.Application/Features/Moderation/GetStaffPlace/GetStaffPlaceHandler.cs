using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.GetStaffPlace;

/// <summary>Opens a place for the team, with what its source says and its open reports.</summary>
public sealed class GetStaffPlaceHandler(ICurrentStaff caller, IPlaceDesk desk)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetStaffPlaceResult> HandleAsync(Guid placeId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is null)
        {
            return new GetStaffPlaceResult.Forbidden();
        }

        return await desk.FindAsync(placeId, cancellationToken) is { } place
            ? new GetStaffPlaceResult.Found(place)
            : new GetStaffPlaceResult.NotFound();
    }
}
