using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.GetPhotoCheck;

/// <summary>Opens a photo from the waiting list.</summary>
public sealed class GetPhotoCheckHandler(ICurrentStaff caller, IPhotoChecks checks, IPhotoStorage storage)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetPhotoCheckResult> HandleAsync(Guid photoId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new GetPhotoCheckResult.Forbidden();
        }

        return await checks.FindAsync(access.StaffId, photoId, cancellationToken) is { } check
            ? new GetPhotoCheckResult.Found(check, ReviewedPhoto.From(check.Photo, storage),
                ReviewedPhoto.From(check.Others, storage))
            : new GetPhotoCheckResult.NotFound();
    }
}
