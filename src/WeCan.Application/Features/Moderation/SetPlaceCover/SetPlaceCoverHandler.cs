using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.Uploads;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.SetPlaceCover;

/// <summary>Gives a place a cover, or replaces the one it has (decision C50).</summary>
/// <remarks>The team looked at the picture before it sent it, so it is shown at once while the place is listed.</remarks>
public sealed class SetPlaceCoverHandler(ICurrentStaff caller, IPlaceDesk desk, PhotoUpload upload,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="placeId">The place, whatever its state.</param>
    /// <param name="input">Where the picture comes from.</param>
    /// <param name="file">The picture as the dashboard sent it.</param>
    /// <param name="cancellationToken">Cancels before it is saved.</param>
    public async Task<SetPlaceCoverResult> HandleAsync(Guid placeId, PlacePhotoInput input, IUploadedFile file,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new SetPlaceCoverResult.Answered(new DecisionResult.Forbidden());
        }

        var (source, field) = PlacePhotoSource.TryCreate(input);
        if (source is null)
        {
            return new SetPlaceCoverResult.Answered(new DecisionResult.Invalid(field));
        }

        if (!upload.IsAvailable)
        {
            return new SetPlaceCoverResult.NotStored(new PhotoUploadResult.Unavailable());
        }

        // Saves the work on a file for a place that does not exist.
        if (await desk.FindAsync(placeId, cancellationToken) is null)
        {
            return new SetPlaceCoverResult.Answered(new DecisionResult.NotFound());
        }

        var stored = await upload.StoreForTeamAsync(access.StaffId, file, cancellationToken);
        return stored is PhotoUploadResult.Stored picture
            ? new SetPlaceCoverResult.Answered(DecisionResult.From(await desk.SetCoverAsync(placeId,
                picture.StorageKey, source, StaffDecision.WithoutReason(access, clock.GetUtcNow()),
                cancellationToken)))
            : new SetPlaceCoverResult.NotStored(stored);
    }
}
