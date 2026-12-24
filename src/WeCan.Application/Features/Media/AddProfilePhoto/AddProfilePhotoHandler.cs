using System.Security.Cryptography;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.AddProfilePhoto;

/// <summary>Adds a photo to the caller's profile. It waits for staff before anybody else sees it (decision C7).</summary>
/// <remarks>
/// The cheap checks come first, so a file is only worked on when it could be added. The key is noted before the files
/// are stored: whatever breaks off afterwards, the hourly tidying finds and deletes them.
/// </remarks>
public sealed class AddProfilePhotoHandler(ICurrentCaller caller, IProfilePhotos photos, IPhotoProcessor processor,
    IPhotoStorage storage, ISharedRateLimits limits, ProfilePhotoReader reader, TimeProvider clock)
{
    private static readonly SharedLimit Uploads =
        new("photo-uploads", PhotoRules.UploadsPerWindow, PhotoRules.UploadWindow);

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

        if (!storage.IsAvailable)
        {
            return new ProfilePhotosResult.StorageUnavailable();
        }

        if (Refused(await photos.CanAddAsync(account.UserId, replaces, cancellationToken)) is { } early)
        {
            return early;
        }

        if (await limits.TryAcquireAsync(Uploads, account.UserId.ToString("D"), cancellationToken) is { } retryAfter)
        {
            return new ProfilePhotosResult.LimitReached(retryAfter);
        }

        switch (await processor.ProcessAsync(file, cancellationToken))
        {
            case PhotoProcessing.NotReadable:
                return new ProfilePhotosResult.NotReadable();
            case PhotoProcessing.TooSmall:
                return new ProfilePhotosResult.TooSmall();
            case PhotoProcessing.TooLarge:
                return new ProfilePhotosResult.TooLarge();
            case PhotoProcessing.Ready ready:
                return await StoreAsync(account.UserId, ready.Photo, replaces, cancellationToken);
            default:
                throw new InvalidOperationException("Unexpected photo processing outcome.");
        }
    }

    private async Task<ProfilePhotosResult> StoreAsync(Guid userId, ProcessedPhoto photo, Guid? replaces,
        CancellationToken cancellationToken)
    {
        // Random, so the address of one photo tells nothing about another or about its owner.
        var key = RandomNumberGenerator.GetHexString(32, lowercase: true);
        await photos.ReserveAsync(key, clock.GetUtcNow() + PhotoRules.UploadLifetime, cancellationToken);
        if (!await storage.SaveAsync(key, photo, cancellationToken))
        {
            return new ProfilePhotosResult.StorageUnavailable();
        }

        return Refused(await photos.AddAsync(userId, key, replaces, clock.GetUtcNow(), cancellationToken))
            ?? await reader.ReadAsync(userId, cancellationToken);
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
