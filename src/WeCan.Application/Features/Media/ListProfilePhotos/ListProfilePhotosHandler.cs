using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Media.ListProfilePhotos;

/// <summary>Lists the caller's own photos, also those that wait for their check or were refused.</summary>
public sealed class ListProfilePhotosHandler(ICurrentCaller caller, ProfilePhotoReader reader)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ProfilePhotosResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetIdentity() is CallerIdentity.Account account
            ? await reader.ReadAsync(account.UserId, cancellationToken)
            : new ProfilePhotosResult.Forbidden();
    }
}
