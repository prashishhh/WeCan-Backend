using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Media.RemoveProfilePhoto;

/// <summary>
/// Takes one of the caller's photos away. Without another approved photo that shows a face, the profile is hidden.
/// </summary>
public sealed class RemoveProfilePhotoHandler(ICurrentCaller caller, IProfilePhotos photos, ProfilePhotoReader reader,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ProfilePhotosResult> HandleAsync(Guid photoId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ProfilePhotosResult.Forbidden();
        }

        return await photos.RemoveAsync(account.UserId, photoId, clock.GetUtcNow(), cancellationToken) switch
        {
            PhotoChange.Done => await reader.ReadAsync(account.UserId, cancellationToken),
            PhotoChange.UnknownPhoto => new ProfilePhotosResult.NotFound(),
            PhotoChange.NotEligible => new ProfilePhotosResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected photo outcome.")
        };
    }
}
