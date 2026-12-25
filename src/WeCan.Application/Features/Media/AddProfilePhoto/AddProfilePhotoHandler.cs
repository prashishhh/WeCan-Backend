using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.Uploads;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Media.AddProfilePhoto;

/// <summary>Adds a photo to the caller's profile. It waits for staff before anybody else sees it (decision C7).</summary>
/// <remarks>The cheap checks come first, so a file is only worked on when it could be added.</remarks>
public sealed class AddProfilePhotoHandler(ICurrentCaller caller, IProfilePhotos photos, PhotoUpload upload,
    ProfilePhotoReader reader, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="file">The picture as the phone sent it.</param>
    /// <param name="replaces">One of the caller's photos whose place it takes, or null.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ProfilePhotosResult> HandleAsync(IUploadedFile file, Guid? replaces,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ProfilePhotosResult.Forbidden();
        }

        if (!upload.IsAvailable)
        {
            return new ProfilePhotosResult.StorageUnavailable();
        }

        if (Refused(await photos.CanAddAsync(account.UserId, replaces, cancellationToken)) is { } early)
        {
            return early;
        }

        return await upload.StoreAsync(account.UserId, file, cancellationToken) switch
        {
            PhotoUploadResult.Stored stored =>
                Refused(await photos.AddAsync(account.UserId, stored.StorageKey, replaces, clock.GetUtcNow(),
                    cancellationToken)) ?? await reader.ReadAsync(account.UserId, cancellationToken),
            PhotoUploadResult.NotReadable => new ProfilePhotosResult.NotReadable(),
            PhotoUploadResult.TooSmall => new ProfilePhotosResult.TooSmall(),
            PhotoUploadResult.TooLarge => new ProfilePhotosResult.TooLarge(),
            PhotoUploadResult.LimitReached limit => new ProfilePhotosResult.LimitReached(limit.RetryAfter),
            PhotoUploadResult.Unavailable => new ProfilePhotosResult.StorageUnavailable(),
            _ => throw new InvalidOperationException("Unexpected upload outcome.")
        };
    }

    private static ProfilePhotosResult? Refused(PhotoChange change) => change switch
    {
        PhotoChange.Done => null,
        PhotoChange.NotEligible => new ProfilePhotosResult.NotEligible(),
        PhotoChange.Full => new ProfilePhotosResult.Full(),
        PhotoChange.UnknownPhoto => new ProfilePhotosResult.NotFound(),
        _ => throw new InvalidOperationException("Unexpected photo outcome.")
    };
}
