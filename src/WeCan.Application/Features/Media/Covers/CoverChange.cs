using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.Uploads;

namespace WeCan.Application.Features.Media.Covers;

/// <summary>Adds a cover, for an event and for a community. It waits for staff before others see it (decision C7).</summary>
public sealed class CoverChange(ICovers covers, PhotoUpload upload, TimeProvider clock)
{
    /// <summary>Adds the picture when the person may.</summary>
    /// <param name="userId">Who adds it.</param>
    /// <param name="subject">The event or community.</param>
    /// <param name="file">The picture as the phone sent it.</param>
    /// <param name="cancellationToken">Cancels the change before it commits.</param>
    public async Task<CoverResult> AddAsync(Guid userId, CoverSubject subject, IUploadedFile file,
        CancellationToken cancellationToken)
    {
        if (!upload.IsAvailable)
        {
            return new CoverResult.NotStored(new PhotoUploadResult.Unavailable());
        }

        if (await covers.CanChangeAsync(userId, subject, clock.GetUtcNow(), cancellationToken) is { } early)
        {
            return new CoverResult.Refused(early);
        }

        var stored = await upload.StoreAsync(userId, file, cancellationToken);
        if (stored is not PhotoUploadResult.Stored picture)
        {
            return new CoverResult.NotStored(stored);
        }

        return await covers.AddAsync(userId, subject, picture.StorageKey, clock.GetUtcNow(), cancellationToken)
            is { } refusal ? new CoverResult.Refused(refusal) : new CoverResult.Added();
    }
}
