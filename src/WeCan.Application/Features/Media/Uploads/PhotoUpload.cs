using System.Security.Cryptography;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.Uploads;

/// <summary>Turns an uploaded file into a stored picture. Profile photos and covers of a person share one daily limit.</summary>
/// <remarks>
/// The key is noted before the files are stored: whatever breaks off afterwards, the hourly tidying finds and deletes
/// them. The caller checks first whether the picture could be used, so a file is only worked on for a reason.
/// </remarks>
public sealed class PhotoUpload(IProfilePhotos photos, IPhotoProcessor processor, IPhotoStorage storage,
    ISharedRateLimits limits, TimeProvider clock)
{
    private static readonly SharedLimit Uploads =
        new("photo-uploads", PhotoRules.UploadsPerWindow, PhotoRules.UploadWindow);

    private static readonly SharedLimit TeamUploads =
        new("staff-photo-uploads", PhotoRules.TeamUploadsPerWindow, PhotoRules.UploadWindow);

    /// <summary>Whether pictures can be stored at all.</summary>
    public bool IsAvailable => storage.IsAvailable;

    /// <summary>Checks the file, draws it anew and stores it.</summary>
    /// <param name="userId">Who uploads it, for the limit.</param>
    /// <param name="file">The picture as the phone sent it.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    public Task<PhotoUploadResult> StoreAsync(Guid userId, IUploadedFile file, CancellationToken cancellationToken) =>
        StoreAsync(Uploads, userId, file, cancellationToken);

    /// <summary>The same for a picture that somebody on the team adds, with a limit of its own.</summary>
    /// <param name="staffId">Who uploads it, for the limit.</param>
    /// <param name="file">The picture as the dashboard sent it.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    public Task<PhotoUploadResult> StoreForTeamAsync(Guid staffId, IUploadedFile file,
        CancellationToken cancellationToken) => StoreAsync(TeamUploads, staffId, file, cancellationToken);

    private async Task<PhotoUploadResult> StoreAsync(SharedLimit limit, Guid uploader, IUploadedFile file,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (await limits.TryAcquireAsync(limit, uploader.ToString("D"), cancellationToken) is { } retryAfter)
        {
            return new PhotoUploadResult.LimitReached(retryAfter);
        }

        return await processor.ProcessAsync(file, cancellationToken) switch
        {
            PhotoProcessing.NotReadable => new PhotoUploadResult.NotReadable(),
            PhotoProcessing.TooSmall => new PhotoUploadResult.TooSmall(),
            PhotoProcessing.TooLarge => new PhotoUploadResult.TooLarge(),
            PhotoProcessing.Ready ready => await SaveAsync(ready.Photo, cancellationToken),
            _ => throw new InvalidOperationException("Unexpected photo processing outcome.")
        };
    }

    private async Task<PhotoUploadResult> SaveAsync(ProcessedPhoto photo, CancellationToken cancellationToken)
    {
        // Random, so the address of one photo tells nothing about another or about its owner.
        var key = RandomNumberGenerator.GetHexString(32, lowercase: true);
        await photos.ReserveAsync(key, clock.GetUtcNow() + PhotoRules.UploadLifetime, cancellationToken);
        return await storage.SaveAsync(key, photo, cancellationToken)
            ? new PhotoUploadResult.Stored(key)
            : new PhotoUploadResult.Unavailable();
    }
}
