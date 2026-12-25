using WeCan.Application.Features.Media.Storage;

namespace WeCan.Application.Features.Media.ProfilePhotos;

/// <summary>Answers with the caller's photos as they are now. Every operation on photos ends with it.</summary>
public sealed class ProfilePhotoReader(IProfilePhotos photos, IPhotoStorage storage)
{
    /// <summary>Reads the photos of an account.</summary>
    internal async Task<ProfilePhotosResult> ReadAsync(Guid userId, CancellationToken cancellationToken) =>
        await photos.ListAsync(userId, cancellationToken) is { } own
            ? new ProfilePhotosResult.Listed(ProfilePhotoView.From(own, storage))
            : new ProfilePhotosResult.NotEligible();
}
