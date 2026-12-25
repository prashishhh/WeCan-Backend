using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.OrderProfilePhotos;

/// <summary>Puts the caller's photos in a new order. The first approved one has to show their face (decision C38).</summary>
public sealed class OrderProfilePhotosHandler(ICurrentCaller caller, IProfilePhotos photos, ProfilePhotoReader reader)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="photoIds">Every photo that has a place, each once.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ProfilePhotosResult> HandleAsync(IReadOnlyList<Guid>? photoIds,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ProfilePhotosResult.Forbidden();
        }

        if (photoIds is null || photoIds.Count is 0 or > PhotoRules.PerProfile
            || photoIds.Distinct().Count() != photoIds.Count)
        {
            return new ProfilePhotosResult.InvalidOrder();
        }

        return await photos.OrderAsync(account.UserId, photoIds, cancellationToken) switch
        {
            PhotoChange.Done => await reader.ReadAsync(account.UserId, cancellationToken),
            PhotoChange.UnknownPhoto => new ProfilePhotosResult.InvalidOrder(),
            PhotoChange.FaceFirst => new ProfilePhotosResult.FaceFirst(),
            PhotoChange.NotEligible => new ProfilePhotosResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected photo outcome.")
        };
    }
}
